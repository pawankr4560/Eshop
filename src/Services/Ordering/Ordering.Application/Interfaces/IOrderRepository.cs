using Ordering.Domain.Entities;
using EShop.Contracts.Events;

namespace Ordering.Application.Interfaces;

public interface IOrderRepository
{
    Task<Order?> GetByIdAsync(Guid orderId, CancellationToken cancellationToken);

    Task<IReadOnlyCollection<Order>> GetByCustomerIdAsync(string customerId, CancellationToken cancellationToken);

    Task AddAsync(Order order, CancellationToken cancellationToken);

    Task AddOrderWithOutboxAsync(
        Order order,
        OrderCreatedIntegrationEvent integrationEvent,
        CancellationToken cancellationToken);

    Task AddOrderSagaWithOutboxAsync(
        Order order,
        OrderSaga saga,
        OrderCreatedIntegrationEvent orderCreatedEvent,
        InventoryReservationRequestedIntegrationEvent reservationRequestedEvent,
        CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
