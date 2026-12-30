using EShop.Contracts.Events;

namespace Ordering.Application.Interfaces;

public interface IIntegrationEventPublisher
{
    Task PublishAsync(OrderCreatedIntegrationEvent integrationEvent, CancellationToken cancellationToken);

    Task PublishAsync(InventoryReservationRequestedIntegrationEvent integrationEvent, CancellationToken cancellationToken);

    Task PublishAsync(PaymentAuthorizationRequestedIntegrationEvent integrationEvent, CancellationToken cancellationToken);

    Task PublishAsync(InventoryReleaseRequestedIntegrationEvent integrationEvent, CancellationToken cancellationToken);
}
