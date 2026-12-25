using Marketing.Domain.Enums;

namespace Marketing.Domain.Entities;

public sealed class Discount
{
    public Guid Id { get; }

    public Guid CampaignId { get; }

    public DiscountType DiscountType { get; }

    public decimal Value { get; }

    public decimal MinimumOrderAmount { get; }

    public decimal? MaximumDiscountAmount { get; }

    public bool IsActive { get; private set; }

    public Discount(
        Guid campaignId,
        DiscountType discountType,
        decimal value,
        decimal minimumOrderAmount = 0,
        decimal? maximumDiscountAmount = null,
        bool isActive = true)
    {
        if (campaignId == Guid.Empty)
        {
            throw new ArgumentException("Campaign ID is required.", nameof(campaignId));
        }

        if (!Enum.IsDefined(discountType))
        {
            throw new ArgumentOutOfRangeException(nameof(discountType), "Discount type is invalid.");
        }

        if (value <= 0 || (discountType == DiscountType.Percentage && value > 100))
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                discountType == DiscountType.Percentage
                    ? "Percentage discount must be greater than zero and at most 100."
                    : "Fixed discount must be greater than zero.");
        }

        if (minimumOrderAmount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(minimumOrderAmount), "Minimum order amount cannot be negative.");
        }

        if (maximumDiscountAmount is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumDiscountAmount), "Maximum discount amount must be positive.");
        }

        Id = Guid.NewGuid();
        CampaignId = campaignId;
        DiscountType = discountType;
        Value = value;
        MinimumOrderAmount = minimumOrderAmount;
        MaximumDiscountAmount = maximumDiscountAmount;
        IsActive = isActive;
    }

    public void Activate()
    {
        if (IsActive)
        {
            throw new InvalidOperationException("The discount is already active.");
        }

        IsActive = true;
    }

    public void Deactivate()
    {
        if (!IsActive)
        {
            throw new InvalidOperationException("The discount is already inactive.");
        }

        IsActive = false;
    }

    public decimal CalculateDiscount(decimal orderAmount)
    {
        if (orderAmount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(orderAmount), "Order amount cannot be negative.");
        }

        if (!IsActive || orderAmount < MinimumOrderAmount)
        {
            return 0m;
        }

        var discountAmount = DiscountType switch
        {
            DiscountType.Percentage => orderAmount / 100m * Value,
            DiscountType.FixedAmount => Value,
            _ => throw new InvalidOperationException("Discount type is invalid.")
        };

        if (MaximumDiscountAmount is decimal maximumDiscountAmount)
        {
            discountAmount = Math.Min(discountAmount, maximumDiscountAmount);
        }

        return Math.Min(discountAmount, orderAmount);
    }
}
