namespace Marketing.Application.Exceptions;

public sealed class CouponNotApplicableException : InvalidOperationException
{
    public CouponNotApplicableException()
        : base("The coupon is expired, inactive, exhausted, or does not meet the order requirements.")
    {
    }
}
