using EShop.Contracts.Events;

namespace Notification.Worker.Messaging;

public interface IOrderCreatedEventProcessor
{
    Task ProcessAsync(OrderCreatedIntegrationEvent integrationEvent, int attemptNumber, CancellationToken cancellationToken);
}
