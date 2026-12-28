using Marketing.Domain.Entities;
using Marketing.Domain.Enums;
using Xunit;

namespace Marketing.UnitTests.Domain;

public sealed class CampaignTests
{
    private static readonly DateTime Start = new(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime End = Start.AddDays(10);

    [Fact]
    public void Create_InitializesDraftCampaign()
    {
        var campaign = Campaign.Create("Winter sale", "Seasonal offer", Start, End);

        Assert.NotEqual(Guid.Empty, campaign.Id);
        Assert.Equal("Winter sale", campaign.Name);
        Assert.Equal(CampaignStatus.Draft, campaign.Status);
        Assert.Empty(campaign.Discounts);
    }

    [Fact]
    public void Create_RejectsEmptyNameAndInvalidDateRange()
    {
        Assert.Throws<ArgumentException>(() => Campaign.Create(" ", "", Start, End));
        Assert.Throws<ArgumentException>(() => Campaign.Create("Sale", "", Start, Start));
        Assert.Throws<ArgumentException>(() => Campaign.Create("Sale", "", End, Start));
    }

    [Fact]
    public void Create_RequiresUtcDates()
    {
        var localTime = DateTime.SpecifyKind(Start, DateTimeKind.Local);

        Assert.Throws<ArgumentException>(() => Campaign.Create("Sale", "", localTime, End));
        Assert.Throws<ArgumentException>(() => Campaign.Create("Sale", "", Start, DateTime.SpecifyKind(End, DateTimeKind.Unspecified)));
    }

    [Fact]
    public void ActivateAndDeactivate_EnforceValidTransitions()
    {
        var campaign = CreateCampaign();

        Assert.Throws<InvalidOperationException>(campaign.Deactivate);
        campaign.Activate(Start.AddDays(-1));
        Assert.Equal(CampaignStatus.Active, campaign.Status);
        Assert.Throws<InvalidOperationException>(() => campaign.Activate(Start));
        campaign.Deactivate();
        Assert.Equal(CampaignStatus.Inactive, campaign.Status);
        Assert.Throws<InvalidOperationException>(campaign.Deactivate);
        campaign.Activate(Start);
        Assert.Equal(CampaignStatus.Active, campaign.Status);
    }

    [Fact]
    public void Activate_RejectsCampaignAfterEndDate()
    {
        var campaign = CreateCampaign();

        Assert.Throws<InvalidOperationException>(() => campaign.Activate(End));
    }

    [Fact]
    public void IsCurrentlyValid_RequiresActiveStatusAndWithinUtcDateWindow()
    {
        var campaign = CreateCampaign();

        Assert.False(campaign.IsCurrentlyValid(Start));
        campaign.Activate(Start.AddDays(-1));
        Assert.False(campaign.IsCurrentlyValid(Start.AddTicks(-1)));
        Assert.True(campaign.IsCurrentlyValid(Start));
        Assert.True(campaign.IsCurrentlyValid(End.AddTicks(-1)));
        Assert.False(campaign.IsCurrentlyValid(End));
        campaign.Deactivate();
        Assert.False(campaign.IsCurrentlyValid(Start.AddDays(1)));
        Assert.Throws<ArgumentException>(() => campaign.IsCurrentlyValid(DateTime.Now));
    }

    [Fact]
    public void MarkExpired_RequiresEndDateAndIsTerminal()
    {
        var campaign = CreateCampaign();

        Assert.Throws<InvalidOperationException>(() => campaign.MarkExpired(Start));
        campaign.MarkExpired(End);
        Assert.Equal(CampaignStatus.Expired, campaign.Status);
        Assert.Throws<InvalidOperationException>(() => campaign.Activate(End));
        Assert.Throws<InvalidOperationException>(() => campaign.MarkExpired(End.AddTicks(1)));
    }

    [Fact]
    public void DiscountsCollection_IsReadOnlyAndOnlyAcceptsAssociatedDiscounts()
    {
        var campaign = CreateCampaign();
        var discount = CreateDiscount(campaign);
        campaign.AddDiscount(discount);

        Assert.Same(discount, Assert.Single(campaign.Discounts));
        var discounts = Assert.IsAssignableFrom<ICollection<Discount>>(campaign.Discounts);
        Assert.Throws<NotSupportedException>(() => discounts.Add(discount));
        Assert.Throws<InvalidOperationException>(() => campaign.AddDiscount(CreateDiscount(CreateCampaign())));
    }

    [Fact]
    public void CalculateDiscount_RequiresActiveCampaignAndAssociatedDiscount()
    {
        var campaign = CreateCampaign();
        var discount = CreateDiscount(campaign);
        campaign.AddDiscount(discount);

        Assert.Throws<InvalidOperationException>(() => campaign.CalculateDiscount(discount, 100m, Start));
        campaign.Activate(Start);
        Assert.Equal(10m, campaign.CalculateDiscount(discount, 100m, Start));
        Assert.Throws<InvalidOperationException>(() => campaign.CalculateDiscount(CreateDiscount(campaign), 100m, Start));
        campaign.MarkExpired(End);
        Assert.Throws<InvalidOperationException>(() => campaign.CalculateDiscount(discount, 100m, End));
    }

    private static Campaign CreateCampaign() => Campaign.Create("Sale", "", Start, End);

    private static Discount CreateDiscount(Campaign campaign) => new(campaign.Id, DiscountType.FixedAmount, 10m);
}

public sealed class DiscountTests
{
    private static readonly Guid CampaignId = Guid.NewGuid();

    [Fact]
    public void PercentageDiscount_CalculatesUsingDecimalAndHonorsCap()
    {
        var discount = new Discount(CampaignId, DiscountType.Percentage, 25m, maximumDiscountAmount: 30m);

        Assert.Equal(25m, discount.CalculateDiscount(100m));
        Assert.Equal(30m, discount.CalculateDiscount(500m));
    }

    [Fact]
    public void PercentageDiscount_OneHundredPercentCannotExceedOrderAmount()
    {
        var discount = new Discount(CampaignId, DiscountType.Percentage, 100m);

        Assert.Equal(12.50m, discount.CalculateDiscount(12.50m));
    }

    [Fact]
    public void FixedDiscount_CannotExceedOrderAmount()
    {
        var discount = new Discount(CampaignId, DiscountType.FixedAmount, 50m);

        Assert.Equal(20m, discount.CalculateDiscount(20m));
    }

    [Fact]
    public void CalculateDiscount_ReturnsZeroBelowMinimumOrWhenInactive()
    {
        var discount = new Discount(CampaignId, DiscountType.FixedAmount, 10m, minimumOrderAmount: 50m);
        Assert.Equal(0m, discount.CalculateDiscount(49.99m));

        discount.Deactivate();
        Assert.Equal(0m, discount.CalculateDiscount(100m));
        discount.Activate();
        Assert.Equal(10m, discount.CalculateDiscount(100m));
    }

    [Fact]
    public void CalculateDiscount_RejectsNegativeOrderAmount()
    {
        var discount = new Discount(CampaignId, DiscountType.FixedAmount, 10m);

        Assert.Throws<ArgumentOutOfRangeException>(() => discount.CalculateDiscount(-1m));
    }

    [Theory]
    [InlineData(DiscountType.Percentage, 0)]
    [InlineData(DiscountType.Percentage, 100.01)]
    [InlineData(DiscountType.FixedAmount, 0)]
    [InlineData(DiscountType.FixedAmount, -1)]
    public void Create_RejectsInvalidDiscountValue(DiscountType type, decimal value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Discount(CampaignId, type, value));
    }

    [Fact]
    public void Create_RejectsInvalidCampaignAndAmounts()
    {
        Assert.Throws<ArgumentException>(() => new Discount(Guid.Empty, DiscountType.FixedAmount, 1m));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Discount(CampaignId, DiscountType.FixedAmount, 1m, minimumOrderAmount: -1m));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Discount(CampaignId, DiscountType.FixedAmount, 1m, maximumDiscountAmount: 0m));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Discount(CampaignId, (DiscountType)42, 1m));
    }
}

public sealed class CouponTests
{
    private static readonly DateTime Start = new(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime End = Start.AddDays(10);

    [Fact]
    public void Create_NormalizesCodeToUppercase()
    {
        var coupon = new Coupon("  spring-sale-10  ", CreateCampaign().Id, End, 2);

        Assert.Equal("SPRING-SALE-10", coupon.Code);
        Assert.Equal(0, coupon.CurrentUsageCount);
        Assert.True(coupon.IsActive);
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("BAD CODE")]
    [InlineData("bad_code")]
    [InlineData("abcdefghijklmnopqrstuvwxyzabcdefghijklmnopqrstuvwxyz")]
    public void Create_RejectsInvalidCode(string code)
    {
        Assert.Throws<ArgumentException>(() => new Coupon(code, Guid.NewGuid(), End, 1));
    }

    [Fact]
    public void Create_RejectsInvalidCampaignExpiryAndUsageLimit()
    {
        Assert.Throws<ArgumentException>(() => new Coupon("SAVE10", Guid.Empty, End, 1));
        Assert.Throws<ArgumentException>(() => new Coupon("SAVE10", Guid.NewGuid(), DateTime.SpecifyKind(End, DateTimeKind.Local), 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Coupon("SAVE10", Guid.NewGuid(), End, 0));
    }

    [Fact]
    public void IsValidFor_RequiresActiveCampaignAndUnexpiredUnusedCoupon()
    {
        var campaign = CreateCampaign();
        var coupon = new Coupon("SAVE10", campaign.Id, End, 2);
        campaign.Activate(Start);

        Assert.False(coupon.IsValidFor(campaign, Start.AddTicks(-1)));
        Assert.True(coupon.IsValidFor(campaign, Start));
        Assert.False(coupon.IsValidFor(campaign, End));

        campaign.Deactivate();
        Assert.False(coupon.IsValidFor(campaign, Start.AddDays(1)));
        Assert.False(coupon.IsValidFor(CreateCampaign(), Start));
    }

    [Fact]
    public void RegisterUsage_IncrementsCountAndStopsAtMaximum()
    {
        var campaign = CreateCampaign();
        campaign.Activate(Start);
        var coupon = new Coupon("SAVE10", campaign.Id, End, 2);

        coupon.RegisterUsage(campaign, Start);
        Assert.Equal(1, coupon.CurrentUsageCount);
        coupon.RegisterUsage(campaign, Start.AddDays(1));
        Assert.Equal(2, coupon.CurrentUsageCount);
        Assert.False(coupon.IsValidFor(campaign, Start.AddDays(1)));
        Assert.Throws<InvalidOperationException>(() => coupon.RegisterUsage(campaign, Start.AddDays(1)));
    }

    [Fact]
    public void Coupon_DeactivationAndInvalidTimePreventUsage()
    {
        var campaign = CreateCampaign();
        campaign.Activate(Start);
        var coupon = new Coupon("SAVE10", campaign.Id, End, 1);

        coupon.Deactivate();
        Assert.False(coupon.IsValidFor(campaign, Start));
        Assert.Throws<InvalidOperationException>(() => coupon.RegisterUsage(campaign, Start));
        coupon.Activate();
        Assert.Throws<ArgumentException>(() => coupon.IsValidFor(campaign, DateTime.Now));
    }

    private static Campaign CreateCampaign() => Campaign.Create("Sale", "", Start, End);
}
