namespace Ordering.Application.DTOs;

public sealed class OrderItemResponse
{
    public int ProductId { get; init; }

    public string ProductName { get; init; } = string.Empty;

    public decimal UnitPrice { get; init; }

    public int Quantity { get; init; }

    public decimal LineTotal { get; init; }
}
