using System.Text.Json;
using EShop.Contracts.Events;
using Inventory.Infrastructure.Saga;
using Inventory.Worker.Configuration;
using Inventory.Worker.Messaging;
using Microsoft.Extensions.Hosting;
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
        var handler = CreateHandler(processor);

        var handling = handler.HandleAsync(
            "inventory.release.requested", Serialize(command), Properties(), 17, acknowledger,
            new RecordingRetryPublisher(), resultPublisher, CancellationToken.None);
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
        var handler = CreateHandler(processor);
        var headers = new Dictionary<string, object?>
        {
            [InventorySagaCommandMessageHandler.OriginalRoutingKeyHeaderName] = "inventory.reservation.requested"
        };

        await handler.HandleAsync("inventory.saga-commands.retry-return", Serialize(command), Properties(headers), 18,
            new RecordingAcknowledger(), new RecordingRetryPublisher(), resultPublisher, CancellationToken.None);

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

        var handling = CreateHandler(new RecordingProcessor()).HandleAsync(
            "inventory.release.requested", Serialize(command), Properties(), 19, acknowledger, retryPublisher, resultPublisher, CancellationToken.None);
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
        await CreateHandler(processor).HandleAsync(
            "inventory.release.requested", Serialize(command), Properties(), 20, firstAcknowledger,
            new RecordingRetryPublisher(), firstPublisher, CancellationToken.None);

        var retryPublisher = new RecordingResultPublisher();
        var retryAcknowledger = new RecordingAcknowledger();
        await CreateHandler(processor).HandleAsync(
            "inventory.release.requested", Serialize(command), Properties(), 21, retryAcknowledger,
            new RecordingRetryPublisher(), retryPublisher, CancellationToken.None);

        Assert.Equal(stableResult, retryPublisher.LastResult);
        Assert.Equal((ulong)21, retryAcknowledger.AckTag);
    }

    [Fact]
    public async Task HandleAsync_MessagingTestReservationFailureForMatchingOrder_PublishesRetryWithoutCallingProcessor()
    {
        var command = new InventoryReservationRequestedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), [new InventoryReservationItem(1, 1)], DateTimeOffset.UtcNow);
        var processor = new RecordingProcessor();
        var retryPublisher = new RecordingRetryPublisher();
        var acknowledger = new RecordingAcknowledger();
        var handler = CreateHandler(processor, command.OrderId.ToString(), "MessagingTest");

        await handler.HandleAsync("inventory.reservation.requested", Serialize(command), Properties(), 22,
            acknowledger, retryPublisher, new RecordingResultPublisher(), CancellationToken.None);

        Assert.Equal(0, processor.ReserveCallCount);
        Assert.Equal(1, retryPublisher.PublishCount);
        Assert.Equal("inventory.reservation.requested", retryPublisher.OriginalRoutingKey);
        Assert.Equal((ulong)22, acknowledger.AckTag);
        Assert.Null(acknowledger.RejectTag);
    }

    [Fact]
    public async Task HandleAsync_ReservationFailureHookAtFinalAttempt_RejectsToDeadLetterRouting()
    {
        var command = new InventoryReservationRequestedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), [new InventoryReservationItem(1, 1)], DateTimeOffset.UtcNow);
        var processor = new RecordingProcessor();
        var retryPublisher = new RecordingRetryPublisher();
        var acknowledger = new RecordingAcknowledger();
        var handler = CreateHandler(processor, command.OrderId.ToString(), "MessagingTest");
        var finalAttemptProperties = Properties(new Dictionary<string, object?>
        {
            [InventorySagaCommandMessageHandler.RetryCountHeaderName] = 2
        });

        await handler.HandleAsync("inventory.reservation.requested", Serialize(command), finalAttemptProperties, 23,
            acknowledger, retryPublisher, new RecordingResultPublisher(), CancellationToken.None);

        Assert.Equal(0, processor.ReserveCallCount);
        Assert.Equal(0, retryPublisher.PublishCount);
        Assert.Null(acknowledger.AckTag);
        Assert.Equal((ulong)23, acknowledger.RejectTag);
        Assert.False(acknowledger.Requeue);
    }

    [Fact]
    public async Task HandleAsync_ReservationFailureHookIsIgnoredOutsideMessagingTestEnvironment()
    {
        var command = new InventoryReservationRequestedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), [new InventoryReservationItem(1, 1)], DateTimeOffset.UtcNow);
        var processor = new RecordingProcessor();
        var resultPublisher = new RecordingResultPublisher();
        var acknowledger = new RecordingAcknowledger();
        var handler = CreateHandler(processor, command.OrderId.ToString(), Environments.Production);

        await handler.HandleAsync("inventory.reservation.requested", Serialize(command), Properties(), 24,
            acknowledger, new RecordingRetryPublisher(), resultPublisher, CancellationToken.None);

        Assert.Equal(1, processor.ReserveCallCount);
        Assert.NotNull(resultPublisher.LastResult);
        Assert.Equal((ulong)24, acknowledger.AckTag);
    }

    private static InventorySagaCommandMessageHandler CreateHandler(
        RecordingProcessor processor,
        string simulatedFailureOrderId = "",
        string environmentName = "Production") => new(
        processor,
        Options.Create(new RabbitMqOptions()),
        Options.Create(new InventoryOptions { SimulateReservationFailureForOrderId = simulatedFailureOrderId }),
        new TestHostEnvironment(environmentName),
        NullLogger<InventorySagaCommandMessageHandler>.Instance);

    private static byte[] Serialize<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    private static RetryMessageProperties Properties(IReadOnlyDictionary<string, object?>? headers = null) => new(
        "application/json", "utf-8", null, null, null, null, null,
        headers ?? new Dictionary<string, object?>());

    private sealed class RecordingProcessor : IInventorySagaCommandProcessor
    {
        public InventorySagaCommandResult? Result { get; init; }
        public Guid? LastEventId { get; private set; }
        public int ReserveCallCount { get; private set; }
        public Task<InventorySagaCommandResult> ReserveAsync(InventoryReservationRequestedIntegrationEvent command, CancellationToken cancellationToken)
        {
            ReserveCallCount++;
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
        public ulong? RejectTag { get; private set; }
        public bool? Requeue { get; private set; }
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

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Inventory.Worker.UnitTests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
