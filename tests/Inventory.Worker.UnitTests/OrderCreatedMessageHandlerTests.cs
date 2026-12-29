using System.Text.Json;
using EShop.Contracts.Events;
using Inventory.Worker.Configuration;
using Inventory.Worker.Messaging;
using Inventory.Infrastructure.Idempotency;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Inventory.Worker.UnitTests;

public sealed class OrderCreatedMessageHandlerTests
{
    [Fact]
    public async Task HandleAsync_ValidEventProcessesAndAcknowledgesMessage()
    {
        var processor = new RecordingProcessor();
        var publisher = new RecordingRetryPublisher();
        var acknowledger = new RecordingAcknowledger();
        var handler = CreateHandler(processor);

        await handler.HandleAsync(Serialize(CreateEvent()), CreateProperties(), 42, acknowledger, publisher, CancellationToken.None);

        Assert.Equal((ulong)42, acknowledger.AcknowledgedDeliveryTag);
        Assert.Null(acknowledger.RejectedDeliveryTag);
        Assert.Equal(1, processor.AttemptNumber);
        Assert.Equal(0, publisher.PublishCount);
    }

    [Fact]
    public async Task HandleAsync_AlreadyProcessedEventAcknowledgesWithoutCallingProcessor()
    {
        var processor = new RecordingProcessor();
        var executor = new RecordingEventExecutor { ReturnAlreadyProcessed = true };
        var publisher = new RecordingRetryPublisher();
        var acknowledger = new RecordingAcknowledger();

        await CreateHandler(processor, executor).HandleAsync(
            Serialize(CreateEvent()), CreateProperties(), 48, acknowledger, publisher, CancellationToken.None);

        Assert.Equal((ulong)48, acknowledger.AcknowledgedDeliveryTag);
        Assert.Equal(0, processor.ProcessCount);
        Assert.Equal(0, publisher.PublishCount);
    }

    [Fact]
    public async Task HandleAsync_FirstFailurePublishesConfirmedRetryBeforeAcknowledgingOriginal()
    {
        var processor = new RecordingProcessor { Failure = new InvalidOperationException("Temporary processing failure.") };
        var publisher = new RecordingRetryPublisher { WaitForConfirmation = true };
        var acknowledger = new RecordingAcknowledger();
        var body = Serialize(CreateEvent());
        var properties = CreateProperties();
        var handler = CreateHandler(processor);

        var handling = handler.HandleAsync(body, properties, 43, acknowledger, publisher, CancellationToken.None);
        await publisher.PublishStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Null(acknowledger.AcknowledgedDeliveryTag);
        Assert.Equal(1, publisher.RetryCount);
        Assert.Equal(body, publisher.PublishedBody);
        Assert.Equal("application/json", publisher.PublishedProperties?.ContentType);

        publisher.Confirm();
        await handling;

        Assert.Equal((ulong)43, acknowledger.AcknowledgedDeliveryTag);
        Assert.Null(acknowledger.RejectedDeliveryTag);
    }

    [Fact]
    public async Task HandleAsync_IncreasesRetryCountFromExistingHeader()
    {
        var processor = new RecordingProcessor { Failure = new InvalidOperationException("Temporary processing failure.") };
        var publisher = new RecordingRetryPublisher();
        var acknowledger = new RecordingAcknowledger();
        var properties = new RetryMessageProperties(
            "application/json", null, "correlation-1", "message-1", "OrderCreatedIntegrationEvent", null, null,
            new Dictionary<string, object?> { [OrderCreatedMessageHandler.RetryCountHeaderName] = 1 });

        await CreateHandler(processor).HandleAsync(
            Serialize(CreateEvent()), properties, 44, acknowledger, publisher, CancellationToken.None);

        Assert.Equal(2, publisher.RetryCount);
        Assert.Equal((ulong)44, acknowledger.AcknowledgedDeliveryTag);
    }

    [Fact]
    public async Task HandleAsync_MaximumAttemptsRejectsMessageForDeadLetterRouting()
    {
        var processor = new RecordingProcessor { Failure = new InvalidOperationException("Permanent processing failure.") };
        var publisher = new RecordingRetryPublisher();
        var acknowledger = new RecordingAcknowledger();
        var properties = CreateProperties(retryCount: 2);

        await CreateHandler(processor).HandleAsync(
            Serialize(CreateEvent()), properties, 45, acknowledger, publisher, CancellationToken.None);

        Assert.Equal((ulong)45, acknowledger.RejectedDeliveryTag);
        Assert.False(acknowledger.Requeue);
        Assert.Null(acknowledger.AcknowledgedDeliveryTag);
        Assert.Equal(0, publisher.PublishCount);
    }

    [Fact]
    public async Task HandleAsync_InvalidJsonIsRetried()
    {
        var processor = new RecordingProcessor();
        var publisher = new RecordingRetryPublisher();
        var acknowledger = new RecordingAcknowledger();

        await CreateHandler(processor).HandleAsync(
            "not-json"u8.ToArray(), CreateProperties(), 46, acknowledger, publisher, CancellationToken.None);

        Assert.Equal(1, publisher.RetryCount);
        Assert.Equal((ulong)46, acknowledger.AcknowledgedDeliveryTag);
        Assert.Null(acknowledger.RejectedDeliveryTag);
    }

    [Fact]
    public async Task HandleAsync_PublisherFailureDoesNotAcknowledgeOriginal()
    {
        var processor = new RecordingProcessor { Failure = new InvalidOperationException("Temporary processing failure.") };
        var publisher = new RecordingRetryPublisher { Failure = new IOException("Retry exchange unavailable.") };
        var acknowledger = new RecordingAcknowledger();

        await Assert.ThrowsAsync<IOException>(() => CreateHandler(processor).HandleAsync(
            Serialize(CreateEvent()), CreateProperties(), 47, acknowledger, publisher, CancellationToken.None));

        Assert.Null(acknowledger.AcknowledgedDeliveryTag);
        Assert.Null(acknowledger.RejectedDeliveryTag);
    }

    private static OrderCreatedMessageHandler CreateHandler(
        RecordingProcessor processor,
        RecordingEventExecutor? executor = null) => new(
        processor,
        executor ?? new RecordingEventExecutor(),
        Options.Create(new RabbitMqOptions()),
        NullLogger<OrderCreatedMessageHandler>.Instance);

    private static byte[] Serialize(OrderCreatedIntegrationEvent integrationEvent) =>
        JsonSerializer.SerializeToUtf8Bytes(integrationEvent, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    private static RetryMessageProperties CreateProperties(int retryCount = 0) => new(
        "application/json",
        "utf-8",
        "correlation-1",
        "message-1",
        "OrderCreatedIntegrationEvent",
        "inventory-worker",
        null,
        retryCount == 0
            ? new Dictionary<string, object?>()
            : new Dictionary<string, object?> { [OrderCreatedMessageHandler.RetryCountHeaderName] = retryCount });

    private static OrderCreatedIntegrationEvent CreateEvent() => new(
        Guid.NewGuid(),
        Guid.NewGuid(),
        "customer-1",
        12.5m,
        [new OrderItemCreatedIntegrationEvent(8, 2)],
        DateTimeOffset.UtcNow);

    private sealed class RecordingProcessor : IOrderCreatedEventProcessor
    {
        public Exception? Failure { get; init; }

        public int AttemptNumber { get; private set; }

        public int ProcessCount { get; private set; }

        public Task ProcessAsync(OrderCreatedIntegrationEvent integrationEvent, int attemptNumber, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ProcessCount++;
            AttemptNumber = attemptNumber;
            return Failure is null ? Task.CompletedTask : Task.FromException(Failure);
        }
    }

    private sealed class RecordingEventExecutor : IIdempotentEventExecutor
    {
        public bool ReturnAlreadyProcessed { get; init; }

        public async Task<EventExecutionResult> ExecuteOnceAsync(
            Guid eventId,
            Func<CancellationToken, Task> process,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ReturnAlreadyProcessed)
            {
                return EventExecutionResult.AlreadyProcessed;
            }

            await process(cancellationToken);
            return EventExecutionResult.Processed;
        }
    }

    private sealed class RecordingRetryPublisher : IRetryMessagePublisher
    {
        public bool WaitForConfirmation { get; init; }

        public Exception? Failure { get; init; }

        public TaskCompletionSource PublishStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private readonly TaskCompletionSource _confirmation = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int PublishCount { get; private set; }

        public int? RetryCount { get; private set; }

        public byte[]? PublishedBody { get; private set; }

        public RetryMessageProperties? PublishedProperties { get; private set; }

        public Task PublishRetryAsync(ReadOnlyMemory<byte> body, RetryMessageProperties originalProperties, int retryCount, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PublishCount++;
            RetryCount = retryCount;
            PublishedBody = body.ToArray();
            PublishedProperties = originalProperties;
            PublishStarted.TrySetResult();
            if (Failure is not null)
            {
                return Task.FromException(Failure);
            }

            return WaitForConfirmation ? _confirmation.Task : Task.CompletedTask;
        }

        public void Confirm() => _confirmation.TrySetResult();
    }

    private sealed class RecordingAcknowledger : IMessageAcknowledger
    {
        public ulong? AcknowledgedDeliveryTag { get; private set; }

        public ulong? RejectedDeliveryTag { get; private set; }

        public bool Requeue { get; private set; }

        public Task AcknowledgeAsync(ulong deliveryTag, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AcknowledgedDeliveryTag = deliveryTag;
            return Task.CompletedTask;
        }

        public Task RejectAsync(ulong deliveryTag, bool requeue, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RejectedDeliveryTag = deliveryTag;
            Requeue = requeue;
            return Task.CompletedTask;
        }
    }
}
