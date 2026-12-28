using System.ComponentModel.DataAnnotations;

namespace Basket.Application.DTOs;

public sealed class AddBasketItemRequest
{
    [Range(1, int.MaxValue)]
    public int ProductId { get; set; }

    [Range(1, int.MaxValue)]
    public int Quantity { get; set; }
}
