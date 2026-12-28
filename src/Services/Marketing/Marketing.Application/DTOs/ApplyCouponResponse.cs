namespace Marketing.Application.DTOs;

public sealed class ApplyCouponResponse
{
    public string CouponCode { get; init; } = string.Empty;

    public decimal OriginalOrderAmount { get; init; }

    public decimal DiscountAmount { get; init; }

    public decimal FinalPayableAmount { get; init; }
}
