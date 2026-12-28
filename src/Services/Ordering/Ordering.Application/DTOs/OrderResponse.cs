using Ordering.Domain.Enums;

namespace Ordering.Application.DTOs;

public sealed class OrderResponse
{
    public Guid OrderId { get; init; }

    public string CustomerId { get; init; } = string.Empty;

    public DateTime OrderDate { get; init; }

    public AddressResponse ShippingAddress { get; init; } = null!;

    public IReadOnlyCollection<OrderItemResponse> Items { get; init; } = Array.Empty<OrderItemResponse>();

    public decimal TotalAmount { get; init; }

    public OrderStatus OrderStatus { get; init; }

    public PaymentStatus PaymentStatus { get; init; }
}
