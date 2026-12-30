using System.Text.Json;
using EShop.Contracts.Events;
using Inventory.Infrastructure.Idempotency;
using Inventory.Worker.Configuration;
using Inventory.Worker.Messaging;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Inventory.Worker.UnitTests;

public sealed class ProcessingFailureSimulationTests
{
    [Fact]
    public async Task Processor_ThrowsOnlyForConfiguredOrderInDevelopment()
    {
        var configuredOrderId = Guid.NewGuid();
        var processor = CreateProcessor(configuredOrderId.ToString(), Environments.Development);

        await Assert.ThrowsAsync<SimulatedInventoryProcessingException>(() =>
            processor.ProcessAsync(CreateEvent(configuredOrderId), 1, TestContext.Current.CancellationToken));

        await processor.ProcessAsync(CreateEvent(Guid.NewGuid()), 1, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Processor_IgnoresConfiguredOrderOutsideDevelopment()
    {
        var configuredOrderId = Guid.NewGuid();
        var processor = CreateProcessor(configuredOrderId.ToString(), Environments.Production);

        await processor.ProcessAsync(CreateEvent(configuredOrderId), 1, TestContext.Current.CancellationToken);
    }

    [Fact]
    public void InventoryOptions_FailureOrderDefaultsToEmpty()
    {
        Assert.Equal(string.Empty, new InventoryOptions().SimulateFailureForOrderId);
    }

    [Fact]
    public async Task MatchingOrderFailureFlowsThroughRetryHandling()
    {
        var configuredOrderId = Guid.NewGuid();
        var processor = CreateProcessor(configuredOrderId.ToString(), Environments.Development);
        var handler = new OrderCreatedMessageHandler(
            processor,
            new ExecutingEventExecutor(),
            Options.Create(new RabbitMqOptions()),
            NullLogger<OrderCreatedMessageHandler>.Instance);
        var retryPublisher = new RecordingRetryPublisher();
        var acknowledger = new RecordingAcknowledger();
        var integrationEvent = CreateEvent(configuredOrderId);
        var body = JsonSerializer.SerializeToUtf8Bytes(integrationEvent, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        await handler.HandleAsync(body, CreateMessageProperties(), 11, acknowledger, retryPublisher, CancellationToken.None);

        Assert.Equal(1, retryPublisher.PublishedRetryCount);
        Assert.Equal((ulong)11, acknowledger.AcknowledgedDeliveryTag);
        Assert.Null(acknowledger.RejectedDeliveryTag);
    }

    private static LoggingOrderCreatedEventProcessor CreateProcessor(string configuredOrderId, string environmentName) => new(
        Options.Create(new InventoryOptions { SimulateFailureForOrderId = configuredOrderId }),
        new TestHostEnvironment(environmentName),
        NullLogger<LoggingOrderCreatedEventProcessor>.Instance);

    private static OrderCreatedIntegrationEvent CreateEvent(Guid orderId) => new(
        Guid.NewGuid(),
        orderId,
        "customer-test",
        19.50m,
        [new OrderItemCreatedIntegrationEvent(17, 1)],
        DateTimeOffset.UtcNow);

    private static RetryMessageProperties CreateMessageProperties() => new(
        "application/json", "utf-8", "correlation-test", "message-test", "OrderCreatedIntegrationEvent", null, null,
        new Dictionary<string, object?>());

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;

        public string ApplicationName { get; set; } = nameof(ProcessingFailureSimulationTests);

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class RecordingRetryPublisher : IRetryMessagePublisher
    {
        public int? PublishedRetryCount { get; private set; }

        public Task PublishRetryAsync(
            ReadOnlyMemory<byte> body,
            RetryMessageProperties originalProperties,
            int retryCount,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PublishedRetryCount = retryCount;
            return Task.CompletedTask;
        }
    }

    private sealed class ExecutingEventExecutor : IIdempotentEventExecutor
    {
        public async Task<EventExecutionResult> ExecuteOnceAsync(
            Guid eventId,
            Func<CancellationToken, Task> process,
            CancellationToken cancellationToken)
        {
            await process(cancellationToken);
            return EventExecutionResult.Processed;
        }
    }

    private sealed class RecordingAcknowledger : IMessageAcknowledger
    {
        public ulong? AcknowledgedDeliveryTag { get; private set; }

        public ulong? RejectedDeliveryTag { get; private set; }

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
            return Task.CompletedTask;
        }
    }
}
