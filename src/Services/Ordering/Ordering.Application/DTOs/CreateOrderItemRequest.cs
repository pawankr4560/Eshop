namespace Ordering.Application.DTOs;

public sealed class CreateOrderItemRequest
{
    public int ProductId { get; init; }

    public int Quantity { get; init; }
}
