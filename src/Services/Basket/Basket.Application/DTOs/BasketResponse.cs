namespace Basket.Application.DTOs;

public sealed class BasketResponse
{
    public string CustomerId { get; init; } = string.Empty;

    public IReadOnlyCollection<BasketItemResponse> Items { get; init; } = Array.Empty<BasketItemResponse>();

    public decimal Total { get; init; }
}
