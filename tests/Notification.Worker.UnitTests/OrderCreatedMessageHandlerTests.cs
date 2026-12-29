using System.Text.Json;
using EShop.Contracts.Events;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Notification.Infrastructure.Idempotency;
using Notification.Worker.Configuration;
using Notification.Worker.Messaging;

namespace Notification.Worker.UnitTests;

public sealed class OrderCreatedMessageHandlerTests
{
    [Fact]
    public async Task HandleAsync_ValidEventProcessesAndAcknowledgesMessage()
    {
        var processor = new RecordingProcessor();
        var ack = new RecordingAcknowledger();
        var retry = new RecordingRetryPublisher();

        await CreateHandler(processor).HandleAsync(Serialize(CreateEvent()), CreateProperties(), 42, ack, retry, CancellationToken.None);

        Assert.Equal(1, processor.ProcessCount);
        Assert.Equal((ulong)42, ack.AcknowledgedDeliveryTag);
        Assert.Null(ack.RejectedDeliveryTag);
        Assert.Equal(0, retry.PublishCount);
    }

    [Fact]
    public async Task HandleAsync_DuplicateAcknowledgesWithoutProcessingAgain()
    {
        var processor = new RecordingProcessor();
        var executor = new RecordingExecutor { ReturnAlreadyProcessed = true };
        var ack = new RecordingAcknowledger();

        await CreateHandler(processor, executor).HandleAsync(
            Serialize(CreateEvent()), CreateProperties(), 43, ack, new RecordingRetryPublisher(), CancellationToken.None);

        Assert.Equal(0, processor.ProcessCount);
        Assert.Equal((ulong)43, ack.AcknowledgedDeliveryTag);
    }

    [Fact]
    public async Task HandleAsync_InvalidJsonRejectsWithoutRequeue()
    {
        var ack = new RecordingAcknowledger();

        await CreateHandler(new RecordingProcessor()).HandleAsync(
            "not-json"u8.ToArray(), CreateProperties(), 57, ack, new RecordingRetryPublisher(), CancellationToken.None);

        Assert.Equal((ulong)57, ack.RejectedDeliveryTag);
        Assert.False(ack.Requeue);
        Assert.Null(ack.AcknowledgedDeliveryTag);
    }

    [Fact]
    public async Task HandleAsync_NullPayloadRejectsWithoutRequeue()
    {
        var ack = new RecordingAcknowledger();

        await CreateHandler(new RecordingProcessor()).HandleAsync(
            "null"u8.ToArray(), CreateProperties(), 63, ack, new RecordingRetryPublisher(), CancellationToken.None);

        Assert.Equal((ulong)63, ack.RejectedDeliveryTag);
        Assert.False(ack.Requeue);
    }

    [Fact]
    public async Task HandleAsync_TransientFailurePublishesRetryBeforeAcknowledging()
    {
        var processor = new RecordingProcessor { Failure = new IOException("database unavailable") };
        var ack = new RecordingAcknowledger();
        var retry = new RecordingRetryPublisher { WaitForConfirmation = true };
        var body = Serialize(CreateEvent());
        var handling = CreateHandler(processor).HandleAsync(body, CreateProperties(), 64, ack, retry, CancellationToken.None);

        await retry.PublishStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Null(ack.AcknowledgedDeliveryTag);
        Assert.Equal(body, retry.Body);
        Assert.Equal(1, retry.RetryCount);
        retry.Confirm();
        await handling;

        Assert.Equal((ulong)64, ack.AcknowledgedDeliveryTag);
    }

    [Fact]
    public async Task HandleAsync_ThirdFailureRejectsForDeadLetterRouting()
    {
        var processor = new RecordingProcessor { Failure = new IOException("database unavailable") };
        var ack = new RecordingAcknowledger();

        await CreateHandler(processor).HandleAsync(
            Serialize(CreateEvent()), CreateProperties(retryCount: 2), 65, ack, new RecordingRetryPublisher(), CancellationToken.None);

        Assert.Equal((ulong)65, ack.RejectedDeliveryTag);
        Assert.False(ack.Requeue);
    }

    [Fact]
    public async Task HandleAsync_RetryPublisherFailureLeavesOriginalUnacknowledged()
    {
        var processor = new RecordingProcessor { Failure = new IOException("database unavailable") };
        var ack = new RecordingAcknowledger();
        var publisher = new RecordingRetryPublisher { Failure = new IOException("retry exchange unavailable") };

        await Assert.ThrowsAsync<IOException>(() => CreateHandler(processor).HandleAsync(
            Serialize(CreateEvent()), CreateProperties(), 66, ack, publisher, CancellationToken.None));

        Assert.Null(ack.AcknowledgedDeliveryTag);
        Assert.Null(ack.RejectedDeliveryTag);
    }

    private static OrderCreatedMessageHandler CreateHandler(
        RecordingProcessor processor,
        RecordingExecutor? executor = null) => new(
        processor,
        executor ?? new RecordingExecutor(),
        Options.Create(new RabbitMqOptions()),
        NullLogger<OrderCreatedMessageHandler>.Instance);

    private static byte[] Serialize(OrderCreatedIntegrationEvent integrationEvent) =>
        JsonSerializer.SerializeToUtf8Bytes(integrationEvent, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    private static RetryMessageProperties CreateProperties(int retryCount = 0) => new(
        "application/json", "utf-8", "corr-1", "msg-1", "OrderCreatedIntegrationEvent", "notification-worker", null,
        retryCount == 0
            ? new Dictionary<string, object?>()
            : new Dictionary<string, object?> { [OrderCreatedMessageHandler.RetryCountHeaderName] = retryCount });

    private static OrderCreatedIntegrationEvent CreateEvent() => new(
        Guid.NewGuid(), Guid.NewGuid(), "customer-1", 12.5m,
        [new OrderItemCreatedIntegrationEvent(8, 2)], DateTimeOffset.UtcNow);

    private sealed class RecordingProcessor : IOrderCreatedEventProcessor
    {
        public Exception? Failure { get; init; }
        public int ProcessCount { get; private set; }

        public Task ProcessAsync(OrderCreatedIntegrationEvent integrationEvent, int attemptNumber, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ProcessCount++;
            return Failure is null ? Task.CompletedTask : Task.FromException(Failure);
        }
    }

    private sealed class RecordingExecutor : IIdempotentEventExecutor
    {
        public bool ReturnAlreadyProcessed { get; init; }

        public async Task<EventExecutionResult> ExecuteOnceAsync(
            Guid eventId,
            Func<CancellationToken, Task> process,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ReturnAlreadyProcessed) return EventExecutionResult.AlreadyProcessed;
            await process(cancellationToken);
            return EventExecutionResult.Processed;
        }
    }

    private sealed class RecordingRetryPublisher : IRetryMessagePublisher
    {
        private readonly TaskCompletionSource _confirmation = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool WaitForConfirmation { get; init; }
        public Exception? Failure { get; init; }
        public int PublishCount { get; private set; }
        public int? RetryCount { get; private set; }
        public byte[]? Body { get; private set; }
        public TaskCompletionSource PublishStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task PublishRetryAsync(ReadOnlyMemory<byte> body, RetryMessageProperties originalProperties, int retryCount, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PublishCount++;
            RetryCount = retryCount;
            Body = body.ToArray();
            PublishStarted.TrySetResult();
            if (Failure is not null) return Task.FromException(Failure);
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
