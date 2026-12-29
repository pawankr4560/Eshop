using System.Text.Json;
using EShop.Contracts.Events;
using Inventory.Infrastructure.Saga;
using Inventory.Worker.Configuration;
using Inventory.Worker.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Inventory.Worker.UnitTests;

public sealed class InventorySagaCommandMessageHandlerTests
{
    [Fact]
    public async Task HandleAsync_PublishesCommittedResultBeforeAcknowledgingCommand()
    {
        var orderId = Guid.NewGuid();
        var command = new InventoryReleaseRequestedIntegrationEvent(Guid.NewGuid(), orderId, Guid.NewGuid(), "cancel", DateTimeOffset.UtcNow);
        var processor = new RecordingProcessor();
        var resultPublisher = new RecordingResultPublisher { WaitForConfirmation = true };
        var acknowledger = new RecordingAcknowledger();
        var handler = CreateHandler(processor, resultPublisher);

        var handling = handler.HandleAsync(
            "inventory.release.requested", Serialize(command), Properties(), 17, acknowledger,
            new RecordingRetryPublisher(), CancellationToken.None);
        await resultPublisher.PublishStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Null(acknowledger.AckTag);
        resultPublisher.Confirm();
        await handling;

        Assert.Equal((ulong)17, acknowledger.AckTag);
        Assert.Equal(command.EventId, processor.LastEventId);
        Assert.Equal("inventory.released", resultPublisher.LastResult?.RoutingKey);
    }

    [Fact]
    public async Task HandleAsync_RetryReturnHeaderRestoresOriginalCommandRoute()
    {
        var command = new InventoryReservationRequestedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), [new InventoryReservationItem(1, 2)], DateTimeOffset.UtcNow);
        var processor = new RecordingProcessor();
        var resultPublisher = new RecordingResultPublisher();
        var handler = CreateHandler(processor, resultPublisher);
        var headers = new Dictionary<string, object?>
        {
            [InventorySagaCommandMessageHandler.OriginalRoutingKeyHeaderName] = "inventory.reservation.requested"
        };

        await handler.HandleAsync("inventory.saga-commands.retry-return", Serialize(command), Properties(headers), 18,
            new RecordingAcknowledger(), new RecordingRetryPublisher(), CancellationToken.None);

        Assert.Equal(command.EventId, processor.LastEventId);
        Assert.Equal("inventory.reservation.succeeded", resultPublisher.LastResult?.RoutingKey);
    }

    [Fact]
    public async Task HandleAsync_UnroutableResultIsRetriedAndCommandIsNotAckedBeforeRetryConfirmation()
    {
        var command = new InventoryReleaseRequestedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "cancel", DateTimeOffset.UtcNow);
        var resultPublisher = new RecordingResultPublisher { Failure = new IOException("RabbitMQ returned the mandatory result publish.") };
        var retryPublisher = new RecordingRetryPublisher { WaitForConfirmation = true };
        var acknowledger = new RecordingAcknowledger();

        var handling = CreateHandler(new RecordingProcessor(), resultPublisher).HandleAsync(
            "inventory.release.requested", Serialize(command), Properties(), 19, acknowledger, retryPublisher, CancellationToken.None);
        await retryPublisher.PublishStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Equal(1, retryPublisher.PublishCount);
        Assert.Equal("inventory.release.requested", retryPublisher.OriginalRoutingKey);
        Assert.Null(acknowledger.AckTag);
        retryPublisher.Confirm();
        await handling;
        Assert.Equal((ulong)19, acknowledger.AckTag);
    }

    [Fact]
    public async Task HandleAsync_RedeliveryCanRepublishTheSameStoredResult()
    {
        var command = new InventoryReleaseRequestedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "cancel", DateTimeOffset.UtcNow);
        var stableResult = new InventorySagaCommandResult(
            "inventory.released", "InventoryReleasedIntegrationEvent", "{\"eventId\":\"stable-result-event-id\"}");
        var processor = new RecordingProcessor { Result = stableResult };
        var firstPublisher = new RecordingResultPublisher { Failure = new IOException("mandatory return") };
        var firstAcknowledger = new RecordingAcknowledger();
        await CreateHandler(processor, firstPublisher).HandleAsync(
            "inventory.release.requested", Serialize(command), Properties(), 20, firstAcknowledger,
            new RecordingRetryPublisher(), CancellationToken.None);

        var retryPublisher = new RecordingResultPublisher();
        var retryAcknowledger = new RecordingAcknowledger();
        await CreateHandler(processor, retryPublisher).HandleAsync(
            "inventory.release.requested", Serialize(command), Properties(), 21, retryAcknowledger,
            new RecordingRetryPublisher(), CancellationToken.None);

        Assert.Equal(stableResult, retryPublisher.LastResult);
        Assert.Equal((ulong)21, retryAcknowledger.AckTag);
    }

    private static InventorySagaCommandMessageHandler CreateHandler(RecordingProcessor processor, RecordingResultPublisher publisher) => new(
        processor, publisher, Options.Create(new RabbitMqOptions()), NullLogger<InventorySagaCommandMessageHandler>.Instance);

    private static byte[] Serialize<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    private static RetryMessageProperties Properties(IReadOnlyDictionary<string, object?>? headers = null) => new(
        "application/json", "utf-8", null, null, null, null, null,
        headers ?? new Dictionary<string, object?>());

    private sealed class RecordingProcessor : IInventorySagaCommandProcessor
    {
        public InventorySagaCommandResult? Result { get; init; }
        public Guid? LastEventId { get; private set; }
        public Task<InventorySagaCommandResult> ReserveAsync(InventoryReservationRequestedIntegrationEvent command, CancellationToken cancellationToken)
        {
            LastEventId = command.EventId;
            return Task.FromResult(Result ?? new InventorySagaCommandResult("inventory.reservation.succeeded", "InventoryReservationSucceededIntegrationEvent", "{}"));
        }
        public Task<InventorySagaCommandResult> ReleaseAsync(InventoryReleaseRequestedIntegrationEvent command, CancellationToken cancellationToken)
        {
            LastEventId = command.EventId;
            return Task.FromResult(Result ?? new InventorySagaCommandResult("inventory.released", "InventoryReleasedIntegrationEvent", "{}"));
        }
    }

    private sealed class RecordingResultPublisher : IInventorySagaResultPublisher
    {
        private readonly TaskCompletionSource _confirmation = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Exception? Failure { get; init; }
        public bool WaitForConfirmation { get; init; }
        public TaskCompletionSource PublishStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public InventorySagaCommandResult? LastResult { get; private set; }
        public async Task PublishAsync(InventorySagaCommandResult result, CancellationToken cancellationToken)
        {
            LastResult = result;
            PublishStarted.TrySetResult();
            if (Failure is not null) throw Failure;
            if (WaitForConfirmation)
                await _confirmation.Task.WaitAsync(cancellationToken);
        }
        public void Confirm() => _confirmation.TrySetResult();
    }

    private sealed class RecordingRetryPublisher : IInventorySagaRetryPublisher
    {
        private readonly TaskCompletionSource _confirmation = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int PublishCount { get; private set; }
        public string? OriginalRoutingKey { get; private set; }
        public bool WaitForConfirmation { get; init; }
        public TaskCompletionSource PublishStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task PublishRetryAsync(ReadOnlyMemory<byte> body, RetryMessageProperties originalProperties, string originalRoutingKey, int retryCount, CancellationToken cancellationToken)
        {
            PublishCount++;
            OriginalRoutingKey = originalRoutingKey;
            PublishStarted.TrySetResult();
            if (WaitForConfirmation)
                await _confirmation.Task.WaitAsync(cancellationToken);
        }
        public void Confirm() => _confirmation.TrySetResult();
    }

    private sealed class RecordingAcknowledger : IMessageAcknowledger
    {
        public ulong? AckTag { get; private set; }
        public Task AcknowledgeAsync(ulong deliveryTag, CancellationToken cancellationToken)
        {
            AckTag = deliveryTag;
            return Task.CompletedTask;
        }
        public Task RejectAsync(ulong deliveryTag, bool requeue, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
