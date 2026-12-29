using System.Text.Json;
using EShop.Contracts.Events;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Payment.Infrastructure.Authorization;
using Payment.Worker.Configuration;
using Payment.Worker.Messaging;
using RabbitMQ.Client.Exceptions;

namespace Payment.Worker.UnitTests;

public sealed class PaymentRequestMessageHandlerTests
{
    [Fact]
    public async Task HandleAsync_PublishesConfirmedSuccessBeforeAcknowledgingRequest()
    {
        var request = CreateRequest();
        var processor = new RecordingProcessor(SuccessResult(request));
        var publisher = new RecordingResultPublisher { WaitForConfirmation = true };
        var acknowledger = new RecordingAcknowledger();

        var handling = CreateHandler(processor, publisher).HandleAsync(
            "payment.authorization.requested", Serialize(request), Properties(), 17,
            acknowledger, new RecordingRetryPublisher(), CancellationToken.None);
        await publisher.PublishStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Null(acknowledger.AckTag);
        publisher.Confirm();
        await handling;

        Assert.Equal((ulong)17, acknowledger.AckTag);
        Assert.Equal(request.EventId, processor.LastEventId);
    }

    [Fact]
    public async Task HandleAsync_PublishesBusinessDeclineAndAcknowledgesRequest()
    {
        var request = CreateRequest();
        var failure = new PaymentAuthorizationProcessingResult(
            nameof(PaymentAuthorizationFailedIntegrationEvent), "{\"failureCode\":\"SIMULATED_DECLINE\"}",
            "payment.authorization.failed");
        var publisher = new RecordingResultPublisher();
        var acknowledger = new RecordingAcknowledger();

        await CreateHandler(new RecordingProcessor(failure), publisher).HandleAsync(
            "payment.authorization.requested", Serialize(request), Properties(), 18,
            acknowledger, new RecordingRetryPublisher(), CancellationToken.None);

        Assert.Equal(failure, publisher.LastResult);
        Assert.Equal((ulong)18, acknowledger.AckTag);
        Assert.Null(acknowledger.RejectTag);
    }

    [Fact]
    public async Task HandleAsync_DuplicateRequestRepublishesThePersistedResult()
    {
        var request = CreateRequest();
        var storedResult = SuccessResult(request);
        var processor = new RecordingProcessor(storedResult);
        var publisher = new RecordingResultPublisher();
        var handler = CreateHandler(processor, publisher);

        await handler.HandleAsync("payment.authorization.requested", Serialize(request), Properties(), 19,
            new RecordingAcknowledger(), new RecordingRetryPublisher(), CancellationToken.None);
        await handler.HandleAsync("payment.authorization.requested", Serialize(request), Properties(), 20,
            new RecordingAcknowledger(), new RecordingRetryPublisher(), CancellationToken.None);

        Assert.Equal(2, processor.CallCount);
        Assert.Equal(storedResult, publisher.LastResult);
        Assert.Equal(2, publisher.Results.Count);
        Assert.All(publisher.Results, result => Assert.Equal(storedResult, result));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HandleAsync_PublisherNackOrReturnRetriesWithoutAcknowledging(bool isReturn)
    {
        var request = CreateRequest();
        var publisher = new RecordingResultPublisher
        {
            Failure = new PublishException(42, isReturn, isReturn ? "unroutable" : "nack")
        };
        var retryPublisher = new RecordingRetryPublisher { WaitForConfirmation = true };
        var acknowledger = new RecordingAcknowledger();

        var handling = CreateHandler(new RecordingProcessor(SuccessResult(request)), publisher).HandleAsync(
            "payment.authorization.requested", Serialize(request), Properties(), 21,
            acknowledger, retryPublisher, CancellationToken.None);
        await retryPublisher.PublishStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Null(acknowledger.AckTag);
        Assert.Equal(1, retryPublisher.PublishCount);
        Assert.Equal(request.EventId, JsonSerializer.Deserialize<PaymentAuthorizationRequestedIntegrationEvent>(
            retryPublisher.Body!, new JsonSerializerOptions(JsonSerializerDefaults.Web))?.EventId);
        retryPublisher.Confirm();
        await handling;

        Assert.Equal((ulong)21, acknowledger.AckTag);
        Assert.Equal(1, retryPublisher.RetryCount);
    }

    [Fact]
    public async Task HandleAsync_ProcessingExceptionRetriesWithStableEventId()
    {
        var request = CreateRequest();
        var retryPublisher = new RecordingRetryPublisher { WaitForConfirmation = true };
        var acknowledger = new RecordingAcknowledger();

        var handling = CreateHandler(new RecordingProcessor(new IOException("PaymentDB unavailable")),
            new RecordingResultPublisher()).HandleAsync(
            "payment.authorization.requested", Serialize(request), Properties(), 22,
            acknowledger, retryPublisher, CancellationToken.None);
        await retryPublisher.PublishStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Null(acknowledger.AckTag);
        Assert.Equal(request.EventId, JsonSerializer.Deserialize<PaymentAuthorizationRequestedIntegrationEvent>(
            retryPublisher.Body!, new JsonSerializerOptions(JsonSerializerDefaults.Web))?.EventId);
        Assert.Equal(1, retryPublisher.RetryCount);
        retryPublisher.Confirm();
        await handling;
        Assert.Equal((ulong)22, acknowledger.AckTag);
    }

    [Fact]
    public async Task HandleAsync_ProcessingExceptionAtMaximumAttemptsRejectsToDeadLetterExchange()
    {
        var options = new RabbitMqOptions { MaxAttempts = 3 };
        var headers = new Dictionary<string, object?> { [PaymentRequestMessageHandler.RetryCountHeaderName] = 2 };
        var acknowledger = new RecordingAcknowledger();
        var retryPublisher = new RecordingRetryPublisher();

        await CreateHandler(new RecordingProcessor(new IOException("Permanent failure")),
            new RecordingResultPublisher(), options).HandleAsync(
            "payment.authorization.requested", Serialize(CreateRequest()), Properties(headers), 23,
            acknowledger, retryPublisher, CancellationToken.None);

        Assert.Equal((ulong)23, acknowledger.RejectTag);
        Assert.False(acknowledger.Requeue);
        Assert.Equal(0, retryPublisher.PublishCount);
    }

    private static PaymentAuthorizationRequestedIntegrationEvent CreateRequest() => new(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 42m, "USD", DateTimeOffset.UtcNow);

    private static PaymentAuthorizationProcessingResult SuccessResult(PaymentAuthorizationRequestedIntegrationEvent request) =>
        new(nameof(PaymentAuthorizationSucceededIntegrationEvent),
            JsonSerializer.Serialize(new PaymentAuthorizationSucceededIntegrationEvent(
                Guid.NewGuid(), request.OrderId, request.PaymentAttemptId, request.Amount, request.Currency, DateTimeOffset.UtcNow),
                new JsonSerializerOptions(JsonSerializerDefaults.Web)),
            "payment.authorization.succeeded");

    private static byte[] Serialize<T>(T value) =>
        JsonSerializer.SerializeToUtf8Bytes(value, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    private static PaymentRetryMessageProperties Properties(IReadOnlyDictionary<string, object?>? headers = null) => new(
        "application/json", "utf-8", null, null, null, null, null,
        headers ?? new Dictionary<string, object?>());

    private static PaymentRequestMessageHandler CreateHandler(
        RecordingProcessor processor,
        RecordingResultPublisher publisher,
        RabbitMqOptions? options = null) => new(
        processor,
        publisher,
        Options.Create(options ?? new RabbitMqOptions()),
        NullLogger<PaymentRequestMessageHandler>.Instance);

    private sealed class RecordingProcessor(PaymentAuthorizationProcessingResult result) : IPaymentAuthorizationProcessor
    {
        public RecordingProcessor(Exception failure) : this((PaymentAuthorizationProcessingResult)null!) => Failure = failure;

        public Exception? Failure { get; }
        public int CallCount { get; private set; }
        public Guid? LastEventId { get; private set; }

        public Task<PaymentAuthorizationProcessingResult> ProcessAsync(
            PaymentAuthorizationRequestedIntegrationEvent request,
            CancellationToken cancellationToken)
        {
            CallCount++;
            LastEventId = request.EventId;
            return Failure is null ? Task.FromResult(result) : Task.FromException<PaymentAuthorizationProcessingResult>(Failure);
        }
    }

    private sealed class RecordingResultPublisher : IPaymentAuthorizationResultPublisher
    {
        private readonly TaskCompletionSource _confirmation = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool WaitForConfirmation { get; init; }
        public Exception? Failure { get; init; }
        public TaskCompletionSource PublishStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<PaymentAuthorizationProcessingResult> Results { get; } = [];
        public PaymentAuthorizationProcessingResult? LastResult => Results.LastOrDefault();

        public async Task PublishAsync(PaymentAuthorizationProcessingResult result, CancellationToken cancellationToken)
        {
            Results.Add(result);
            PublishStarted.TrySetResult();
            if (Failure is not null)
                throw Failure;
            if (WaitForConfirmation)
                await _confirmation.Task.WaitAsync(cancellationToken);
        }

        public void Confirm() => _confirmation.TrySetResult();
    }

    private sealed class RecordingRetryPublisher : IPaymentRetryMessagePublisher
    {
        private readonly TaskCompletionSource _confirmation = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool WaitForConfirmation { get; init; }
        public int PublishCount { get; private set; }
        public int RetryCount { get; private set; }
        public string? OriginalRoutingKey { get; private set; }
        public byte[]? Body { get; private set; }
        public TaskCompletionSource PublishStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task PublishRetryAsync(ReadOnlyMemory<byte> body, PaymentRetryMessageProperties originalProperties,
            string originalRoutingKey, int retryCount, CancellationToken cancellationToken)
        {
            PublishCount++;
            RetryCount = retryCount;
            OriginalRoutingKey = originalRoutingKey;
            Body = body.ToArray();
            PublishStarted.TrySetResult();
            if (WaitForConfirmation)
                await _confirmation.Task.WaitAsync(cancellationToken);
        }

        public void Confirm() => _confirmation.TrySetResult();
    }

    private sealed class RecordingAcknowledger : IPaymentMessageAcknowledger
    {
        public ulong? AckTag { get; private set; }
        public ulong? RejectTag { get; private set; }
        public bool Requeue { get; private set; }
        public Task AcknowledgeAsync(ulong deliveryTag, CancellationToken cancellationToken)
        {
            AckTag = deliveryTag;
            return Task.CompletedTask;
        }
        public Task RejectAsync(ulong deliveryTag, bool requeue, CancellationToken cancellationToken)
        {
            RejectTag = deliveryTag;
            Requeue = requeue;
            return Task.CompletedTask;
        }
    }
}
