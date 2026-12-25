using System.ComponentModel.DataAnnotations;

namespace Marketing.Application.DTOs;

public sealed class ApplyCouponRequest
{
    [Required]
    [StringLength(50, MinimumLength = 1)]
    public string CouponCode { get; init; } = string.Empty;

    [Range(typeof(decimal), "0", "79228162514264337593543950335")]
    public decimal OrderAmount { get; init; }
}
