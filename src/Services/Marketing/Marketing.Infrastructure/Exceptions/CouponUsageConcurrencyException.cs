namespace Marketing.Infrastructure.Exceptions;

public sealed class CouponUsageConcurrencyException : InvalidOperationException
{
    public CouponUsageConcurrencyException(Guid couponId)
        : base($"Coupon '{couponId}' was changed by another operation. Reload it and retry.")
    {
    }
}
