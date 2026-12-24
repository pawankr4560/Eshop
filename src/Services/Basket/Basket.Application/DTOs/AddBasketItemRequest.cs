namespace Basket.Application.DTOs;

public sealed class AddBasketItemRequest
{
    public int ProductId { get; set; }

    public int Quantity { get; set; }
}
