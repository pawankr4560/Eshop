namespace Marketing.Application.Exceptions;

public sealed class CouponNotFoundException : InvalidOperationException
{
    public CouponNotFoundException(string code)
        : base($"Coupon '{code}' was not found.")
    {
    }
}
