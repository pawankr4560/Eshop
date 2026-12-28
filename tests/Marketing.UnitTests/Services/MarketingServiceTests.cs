using Marketing.Application.DTOs;
using Marketing.Application.Exceptions;
using Marketing.Application.Interfaces;
using Marketing.Application.Services;
using Marketing.Domain.Entities;
using Marketing.Domain.Enums;
using Moq;
using Xunit;

namespace Marketing.UnitTests.Services;

public sealed class MarketingServiceTests
{
    private readonly Mock<ICampaignRepository> _campaignRepository = new();
    private readonly Mock<ICouponRepository> _couponRepository = new();

    private MarketingService CreateService() => new(_campaignRepository.Object, _couponRepository.Object);

    [Fact]
    public async Task CreateCampaignAsync_CreatesCampaignAndAssociatedDiscounts()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        Campaign? addedCampaign = null;
        _campaignRepository
            .Setup(repository => repository.AddAsync(It.IsAny<Campaign>(), cancellationToken))
            .Callback<Campaign, CancellationToken>((campaign, _) => addedCampaign = campaign)
            .Returns(Task.CompletedTask);
        var request = CreateCampaignRequest(new CreateDiscountRequest
        {
            DiscountType = DiscountType.Percentage,
            Value = 15m,
            MinimumOrderAmount = 20m,
            MaximumDiscountAmount = 25m
        });

        var response = await CreateService().CreateCampaignAsync(request, cancellationToken);

        Assert.NotNull(addedCampaign);
        Assert.Equal(request.Name, response.Name);
        Assert.Equal(CampaignStatus.Draft, response.Status);
        var discount = Assert.Single(response.Discounts);
        Assert.Equal(DiscountType.Percentage, discount.DiscountType);
        Assert.Equal(15m, discount.Value);
        Assert.Equal(addedCampaign.Id, discount.CampaignId);
        _campaignRepository.Verify(repository => repository.AddAsync(addedCampaign, cancellationToken), Times.Once);
    }

    [Fact]
    public async Task GetCampaignByIdAsync_ReturnsCampaignOrThrowsWhenMissing()
    {
        var campaign = CreateCampaign();
        var cancellationToken = TestContext.Current.CancellationToken;
        _campaignRepository
            .Setup(repository => repository.GetByIdAsync(campaign.Id, cancellationToken))
            .ReturnsAsync(campaign);

        var response = await CreateService().GetCampaignByIdAsync(campaign.Id, cancellationToken);

        Assert.Equal(campaign.Id, response.Id);
        Assert.Equal(campaign.Name, response.Name);

        _campaignRepository
            .Setup(repository => repository.GetByIdAsync(Guid.Empty, cancellationToken))
            .ReturnsAsync((Campaign?)null);
        await Assert.ThrowsAsync<CampaignNotFoundException>(() =>
            CreateService().GetCampaignByIdAsync(Guid.Empty, cancellationToken));
    }

    [Fact]
    public async Task GetCampaignsAsync_MapsAllCampaigns()
    {
        var campaigns = new[] { CreateCampaign(), CreateCampaign() };
        _campaignRepository
            .Setup(repository => repository.GetAllAsync(TestContext.Current.CancellationToken))
            .ReturnsAsync((IReadOnlyCollection<Campaign>)campaigns);

        var result = await CreateService().GetCampaignsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, result.Count);
        Assert.Equal(campaigns.Select(campaign => campaign.Id), result.Select(campaign => campaign.Id));
    }

    [Fact]
    public async Task ActivateAndDeactivateCampaignAsync_ApplyDomainTransitionsAndPersist()
    {
        var campaign = CreateCampaign();
        _campaignRepository
            .Setup(repository => repository.GetByIdAsync(campaign.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(campaign);
        _campaignRepository
            .Setup(repository => repository.UpdateAsync(campaign, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        var service = CreateService();

        var active = await service.ActivateCampaignAsync(campaign.Id, TestContext.Current.CancellationToken);
        var inactive = await service.DeactivateCampaignAsync(campaign.Id, TestContext.Current.CancellationToken);

        Assert.Equal(CampaignStatus.Active, active.Status);
        Assert.Equal(CampaignStatus.Inactive, inactive.Status);
        _campaignRepository.Verify(repository => repository.UpdateAsync(campaign, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task ActivateCampaignAsync_RejectsInvalidStateAndMissingCampaign()
    {
        var campaign = CreateCampaign();
        _campaignRepository
            .Setup(repository => repository.GetByIdAsync(campaign.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(campaign);
        var service = CreateService();

        await Assert.ThrowsAsync<MarketingValidationException>(() =>
            service.DeactivateCampaignAsync(campaign.Id, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<CampaignNotFoundException>(() =>
            service.ActivateCampaignAsync(Guid.NewGuid(), TestContext.Current.CancellationToken));
        _campaignRepository.Verify(repository => repository.UpdateAsync(It.IsAny<Campaign>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateCouponAsync_RequiresCampaignAndPersistsNormalizedCoupon()
    {
        var campaign = CreateCampaign();
        SetupCampaign(campaign);
        Coupon? addedCoupon = null;
        _couponRepository
            .Setup(repository => repository.AddAsync(It.IsAny<Coupon>(), It.IsAny<CancellationToken>()))
            .Callback<Coupon, CancellationToken>((coupon, _) => addedCoupon = coupon)
            .Returns(Task.CompletedTask);
        var request = new CreateCouponRequest
        {
            Code = " spring-sale ",
            CampaignId = campaign.Id,
            ExpiryDateUtc = DateTime.UtcNow.AddDays(1),
            MaximumUsageCount = 3
        };

        var response = await CreateService().CreateCouponAsync(request, TestContext.Current.CancellationToken);

        Assert.NotNull(addedCoupon);
        Assert.Equal("SPRING-SALE", response.Code);
        Assert.Equal(campaign.Id, response.CampaignId);
        Assert.Equal(0, response.CurrentUsageCount);
        _couponRepository.Verify(repository => repository.AddAsync(addedCoupon, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetCouponByCodeAsync_NormalizesLookupCodeAndReturnsCoupon()
    {
        var campaign = CreateCampaign();
        var coupon = CreateCoupon(campaign, "SPRING-SALE");
        _couponRepository
            .Setup(repository => repository.GetByCodeAsync("SPRING-SALE", TestContext.Current.CancellationToken))
            .ReturnsAsync(coupon);

        var response = await CreateService().GetCouponByCodeAsync(" spring-sale ", TestContext.Current.CancellationToken);

        Assert.Equal("SPRING-SALE", response.Code);
        Assert.Equal(coupon.Id, response.Id);
    }

    [Fact]
    public async Task ApplyCouponAsync_CalculatesDiscountAndUpdatesUsageAfterSuccess()
    {
        var campaign = CreateActiveCampaign(DiscountType.FixedAmount, 20m);
        var coupon = CreateCoupon(campaign, "SAVE20");
        SetupCampaign(campaign);
        _couponRepository
            .Setup(repository => repository.GetByCodeAsync("SAVE20", It.IsAny<CancellationToken>()))
            .ReturnsAsync(coupon);
        Coupon? updatedCoupon = null;
        _couponRepository
            .Setup(repository => repository.UpdateAsync(coupon, It.IsAny<CancellationToken>()))
            .Callback<Coupon, CancellationToken>((updated, _) => updatedCoupon = updated)
            .Returns(Task.CompletedTask);

        var response = await CreateService().ApplyCouponAsync(
            new ApplyCouponRequest { CouponCode = " save20 ", OrderAmount = 100m },
            TestContext.Current.CancellationToken);

        Assert.Equal(100m, response.OriginalOrderAmount);
        Assert.Equal(20m, response.DiscountAmount);
        Assert.Equal(80m, response.FinalPayableAmount);
        Assert.Equal("SAVE20", response.CouponCode);
        Assert.Same(coupon, updatedCoupon);
        Assert.Equal(1, coupon.CurrentUsageCount);
        _couponRepository.Verify(repository => repository.UpdateAsync(coupon, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ApplyCouponAsync_UsesMinimumOrderAndMaximumDiscountRules()
    {
        var campaign = CreateActiveCampaign(DiscountType.Percentage, 50m, minimumOrder: 100m, maximumDiscount: 15m);
        var coupon = CreateCoupon(campaign, "CAP15");
        SetupCampaign(campaign);
        _couponRepository
            .Setup(repository => repository.GetByCodeAsync("CAP15", It.IsAny<CancellationToken>()))
            .ReturnsAsync(coupon);
        _couponRepository
            .Setup(repository => repository.UpdateAsync(coupon, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        var service = CreateService();

        await Assert.ThrowsAsync<CouponNotApplicableException>(() => service.ApplyCouponAsync(
            new ApplyCouponRequest { CouponCode = coupon.Code, OrderAmount = 99m },
            TestContext.Current.CancellationToken));
        Assert.Equal(0, coupon.CurrentUsageCount);
        _couponRepository.Verify(repository => repository.UpdateAsync(coupon, It.IsAny<CancellationToken>()), Times.Never);

        var response = await service.ApplyCouponAsync(
            new ApplyCouponRequest { CouponCode = coupon.Code, OrderAmount = 200m },
            TestContext.Current.CancellationToken);
        Assert.Equal(15m, response.DiscountAmount);
        Assert.Equal(185m, response.FinalPayableAmount);
        Assert.Equal(1, coupon.CurrentUsageCount);
    }

    [Fact]
    public async Task ApplyCouponAsync_RejectsMissingCouponOrCampaignWithoutIncrementingUsage()
    {
        var missingCampaignCoupon = new Coupon("ORPHAN", Guid.NewGuid(), DateTime.UtcNow.AddDays(1), 2);
        _couponRepository
            .Setup(repository => repository.GetByCodeAsync("MISSING", It.IsAny<CancellationToken>()))
            .ReturnsAsync((Coupon?)null);
        _couponRepository
            .Setup(repository => repository.GetByCodeAsync("ORPHAN", It.IsAny<CancellationToken>()))
            .ReturnsAsync(missingCampaignCoupon);

        var service = CreateService();
        await Assert.ThrowsAsync<CouponNotFoundException>(() => service.ApplyCouponAsync(
            new ApplyCouponRequest { CouponCode = "MISSING", OrderAmount = 10m },
            TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<CampaignNotFoundException>(() => service.ApplyCouponAsync(
            new ApplyCouponRequest { CouponCode = "ORPHAN", OrderAmount = 10m },
            TestContext.Current.CancellationToken));

        Assert.Equal(0, missingCampaignCoupon.CurrentUsageCount);
        _couponRepository.Verify(repository => repository.UpdateAsync(It.IsAny<Coupon>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ApplyCouponAsync_RejectsExpiredCouponAndExpiredCampaign()
    {
        var activeCampaign = CreateActiveCampaign(DiscountType.FixedAmount, 5m);
        var expiredCoupon = new Coupon("OLD", activeCampaign.Id, DateTime.UtcNow.AddSeconds(-1), 2);
        SetupCampaign(activeCampaign);
        _couponRepository
            .Setup(repository => repository.GetByCodeAsync("OLD", It.IsAny<CancellationToken>()))
            .ReturnsAsync(expiredCoupon);

        var expiredCampaign = Campaign.Create(
            "Expired",
            "",
            DateTime.UtcNow.AddDays(-3),
            DateTime.UtcNow.AddDays(-2));
        expiredCampaign.AddDiscount(new Discount(expiredCampaign.Id, DiscountType.FixedAmount, 5m));
        expiredCampaign.MarkExpired(DateTime.UtcNow);
        var couponForExpiredCampaign = CreateCoupon(expiredCampaign, "PAST-CAMPAIGN");
        _campaignRepository
            .Setup(repository => repository.GetByIdAsync(expiredCampaign.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(expiredCampaign);
        _couponRepository
            .Setup(repository => repository.GetByCodeAsync("PAST-CAMPAIGN", It.IsAny<CancellationToken>()))
            .ReturnsAsync(couponForExpiredCampaign);

        var service = CreateService();
        await Assert.ThrowsAsync<CouponNotApplicableException>(() => service.ApplyCouponAsync(
            new ApplyCouponRequest { CouponCode = "OLD", OrderAmount = 50m },
            TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<CouponNotApplicableException>(() => service.ApplyCouponAsync(
            new ApplyCouponRequest { CouponCode = "PAST-CAMPAIGN", OrderAmount = 50m },
            TestContext.Current.CancellationToken));

        Assert.Equal(0, expiredCoupon.CurrentUsageCount);
        Assert.Equal(0, couponForExpiredCampaign.CurrentUsageCount);
    }

    [Fact]
    public async Task ApplyCouponAsync_EnforcesUsageLimitAndDoesNotPersistRejectedUse()
    {
        var campaign = CreateActiveCampaign(DiscountType.FixedAmount, 5m);
        var coupon = CreateCoupon(campaign, "ONCE", maximumUses: 1);
        SetupCampaign(campaign);
        _couponRepository
            .Setup(repository => repository.GetByCodeAsync("ONCE", It.IsAny<CancellationToken>()))
            .ReturnsAsync(coupon);
        _couponRepository
            .Setup(repository => repository.UpdateAsync(coupon, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        var service = CreateService();
        var request = new ApplyCouponRequest { CouponCode = coupon.Code, OrderAmount = 25m };

        await service.ApplyCouponAsync(request, TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<CouponNotApplicableException>(() =>
            service.ApplyCouponAsync(request, TestContext.Current.CancellationToken));

        Assert.Equal(1, coupon.CurrentUsageCount);
        _couponRepository.Verify(repository => repository.UpdateAsync(coupon, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ApplyCouponAsync_RejectsNegativeAmountAndNoDiscountWithoutUsage()
    {
        var campaign = CreateActiveCampaign(DiscountType.FixedAmount, 5m, minimumOrder: 20m);
        var coupon = CreateCoupon(campaign, "MINIMUM");
        SetupCampaign(campaign);
        _couponRepository
            .Setup(repository => repository.GetByCodeAsync("MINIMUM", It.IsAny<CancellationToken>()))
            .ReturnsAsync(coupon);

        var service = CreateService();
        await Assert.ThrowsAsync<MarketingValidationException>(() => service.ApplyCouponAsync(
            new ApplyCouponRequest { CouponCode = coupon.Code, OrderAmount = -1m },
            TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<CouponNotApplicableException>(() => service.ApplyCouponAsync(
            new ApplyCouponRequest { CouponCode = coupon.Code, OrderAmount = 10m },
            TestContext.Current.CancellationToken));

        Assert.Equal(0, coupon.CurrentUsageCount);
        _couponRepository.Verify(repository => repository.UpdateAsync(It.IsAny<Coupon>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ServiceMethods_PropagateCancellationTokenToRepositories()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        _campaignRepository
            .Setup(repository => repository.GetAllAsync(cancellationToken))
            .ReturnsAsync((IReadOnlyCollection<Campaign>)Array.Empty<Campaign>());

        await CreateService().GetCampaignsAsync(cancellationToken);

        _campaignRepository.Verify(repository => repository.GetAllAsync(cancellationToken), Times.Once);
    }

    private void SetupCampaign(Campaign campaign) =>
        _campaignRepository
            .Setup(repository => repository.GetByIdAsync(campaign.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(campaign);

    private static Campaign CreateCampaign()
    {
        var now = DateTime.UtcNow;
        return Campaign.Create("Spring sale", "Seasonal campaign", now.AddDays(-1), now.AddDays(2));
    }

    private static Campaign CreateActiveCampaign(
        DiscountType type,
        decimal value,
        decimal minimumOrder = 0m,
        decimal? maximumDiscount = null)
    {
        var campaign = CreateCampaign();
        campaign.AddDiscount(new Discount(campaign.Id, type, value, minimumOrder, maximumDiscount));
        campaign.Activate(DateTime.UtcNow);
        return campaign;
    }

    private static Coupon CreateCoupon(Campaign campaign, string code, int maximumUses = 5) =>
        new(code, campaign.Id, DateTime.UtcNow.AddDays(1), maximumUses);

    private static CreateCampaignRequest CreateCampaignRequest(params CreateDiscountRequest[] discounts)
    {
        var now = DateTime.UtcNow;
        return new CreateCampaignRequest
        {
            Name = "Spring sale",
            Description = "Seasonal campaign",
            StartDateUtc = now.AddDays(-1),
            EndDateUtc = now.AddDays(2),
            Discounts = discounts
        };
    }
}
