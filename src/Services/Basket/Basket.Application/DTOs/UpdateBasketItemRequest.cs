using System.ComponentModel.DataAnnotations;

namespace Basket.Application.DTOs;

public sealed class UpdateBasketItemRequest
{
    [Range(1, int.MaxValue)]
    public int Quantity { get; set; }
}
