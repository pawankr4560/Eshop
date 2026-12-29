using EShop.Contracts.Events;

namespace Notification.Worker.Messaging;

public sealed class LoggingOrderCreatedEventProcessor(ILogger<LoggingOrderCreatedEventProcessor> logger)
    : IOrderCreatedEventProcessor
{
    public Task ProcessAsync(
        OrderCreatedIntegrationEvent integrationEvent,
        int attemptNumber,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        logger.LogInformation(
            "Received order-created event {EventId} for order {OrderId} and customer {CustomerId} with total {TotalAmount} and {ItemCount} items on attempt {AttemptNumber}.",
            integrationEvent.EventId,
            integrationEvent.OrderId,
            integrationEvent.CustomerId,
            integrationEvent.TotalAmount,
            integrationEvent.Items.Count,
            attemptNumber);
        logger.LogInformation(
            "Simulated sending an order confirmation notification for order {OrderId} to customer {CustomerId}.",
            integrationEvent.OrderId,
            integrationEvent.CustomerId);
        return Task.CompletedTask;
    }
}
