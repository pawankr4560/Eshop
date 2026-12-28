using System.ComponentModel.DataAnnotations;
using Marketing.Domain.Enums;

namespace Marketing.Application.DTOs;

public sealed class CreateDiscountRequest
{
    public DiscountType DiscountType { get; init; }

    [Range(typeof(decimal), "0.01", "79228162514264337593543950335")]
    public decimal Value { get; init; }

    [Range(typeof(decimal), "0", "79228162514264337593543950335")]
    public decimal MinimumOrderAmount { get; init; }

    [Range(typeof(decimal), "0.01", "79228162514264337593543950335")]
    public decimal? MaximumDiscountAmount { get; init; }

    public bool IsActive { get; init; } = true;
}
