using Ordering.Application.DTOs;

namespace Ordering.Application.Services;

public interface IOrderService
{
    Task<OrderResponse> CreateOrderAsync(string customerId, CreateOrderRequest request, CancellationToken cancellationToken);

    Task<OrderResponse> GetOrderByIdAsync(string customerId, Guid orderId, CancellationToken cancellationToken);

    Task<IReadOnlyCollection<OrderResponse>> GetOrdersByCustomerAsync(string customerId, CancellationToken cancellationToken);

    Task<OrderResponse> CancelOrderAsync(string customerId, Guid orderId, CancellationToken cancellationToken);
}
