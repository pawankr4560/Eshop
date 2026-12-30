using EShop.Contracts.Events;
using Inventory.Worker.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Inventory.Worker.Messaging;

public sealed class LoggingOrderCreatedEventProcessor(
    IOptions<InventoryOptions> options,
    IHostEnvironment environment,
    ILogger<LoggingOrderCreatedEventProcessor> logger) : IOrderCreatedEventProcessor
{
    private readonly InventoryOptions _options = options.Value;

    public Task ProcessAsync(
        OrderCreatedIntegrationEvent integrationEvent,
        int attemptNumber,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (environment.IsDevelopment() &&
            Guid.TryParse(_options.SimulateFailureForOrderId, out var configuredOrderId) &&
            configuredOrderId == integrationEvent.OrderId)
        {
            throw new SimulatedInventoryProcessingException();
        }

        logger.LogInformation(
            "Processed order-created event {EventId} for order {OrderId}, total {TotalAmount}, and {ItemCount} items on attempt {AttemptNumber}.",
            integrationEvent.EventId,
            integrationEvent.OrderId,
            integrationEvent.TotalAmount,
            integrationEvent.Items.Count,
            attemptNumber);
        return Task.CompletedTask;
    }
}

public sealed class SimulatedInventoryProcessingException()
    : Exception("Development-only inventory processing failure was simulated for the configured order.");
