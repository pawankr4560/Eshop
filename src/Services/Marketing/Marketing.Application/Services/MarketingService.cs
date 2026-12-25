using Marketing.Application.DTOs;
using Marketing.Application.Exceptions;
using Marketing.Application.Interfaces;
using Marketing.Domain.Entities;

namespace Marketing.Application.Services;

public sealed class MarketingService : IMarketingService
{
    private readonly ICampaignRepository _campaignRepository;
    private readonly ICouponRepository _couponRepository;

    public MarketingService(ICampaignRepository campaignRepository, ICouponRepository couponRepository)
    {
        _campaignRepository = campaignRepository;
        _couponRepository = couponRepository;
    }

    public async Task<CampaignResponse> CreateCampaignAsync(
        CreateCampaignRequest request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw new MarketingValidationException("Campaign request is required.");
        }

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            throw new MarketingValidationException("Campaign name is required.");
        }

        if (request.StartDateUtc is not DateTime startDateUtc || request.EndDateUtc is not DateTime endDateUtc)
        {
            throw new MarketingValidationException("Campaign start and end dates are required.");
        }

        if (request.Discounts is null)
        {
            throw new MarketingValidationException("Campaign discounts cannot be null.");
        }

        try
        {
            var campaign = Campaign.Create(request.Name, request.Description, startDateUtc, endDateUtc);
            foreach (var discountRequest in request.Discounts)
            {
                if (discountRequest is null)
                {
                    throw new MarketingValidationException("Campaign discounts cannot contain null values.");
                }

                campaign.AddDiscount(new Discount(
                    campaign.Id,
                    discountRequest.DiscountType,
                    discountRequest.Value,
                    discountRequest.MinimumOrderAmount,
                    discountRequest.MaximumDiscountAmount,
                    discountRequest.IsActive));
            }

            await _campaignRepository.AddAsync(campaign, cancellationToken);
            return MapCampaign(campaign);
        }
        catch (ArgumentException)
        {
            throw new MarketingValidationException("Campaign details or discounts are invalid.");
        }
    }

    public async Task<CampaignResponse> GetCampaignByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var campaign = await _campaignRepository.GetByIdAsync(id, cancellationToken)
            ?? throw new CampaignNotFoundException(id);
        return MapCampaign(campaign);
    }

    public async Task<IReadOnlyCollection<CampaignResponse>> GetCampaignsAsync(CancellationToken cancellationToken)
    {
        var campaigns = await _campaignRepository.GetAllAsync(cancellationToken);
        return campaigns.Select(MapCampaign).ToArray();
    }

    public async Task<CampaignResponse> ActivateCampaignAsync(Guid id, CancellationToken cancellationToken)
    {
        var campaign = await GetCampaignAsync(id, cancellationToken);
        try
        {
            campaign.Activate(DateTime.UtcNow);
        }
        catch (InvalidOperationException)
        {
            throw new MarketingValidationException("Campaign cannot be activated in its current state or date range.");
        }

        await _campaignRepository.UpdateAsync(campaign, cancellationToken);
        return MapCampaign(campaign);
    }

    public async Task<CampaignResponse> DeactivateCampaignAsync(Guid id, CancellationToken cancellationToken)
    {
        var campaign = await GetCampaignAsync(id, cancellationToken);
        try
        {
            campaign.Deactivate();
        }
        catch (InvalidOperationException)
        {
            throw new MarketingValidationException("Only an active campaign can be deactivated.");
        }

        await _campaignRepository.UpdateAsync(campaign, cancellationToken);
        return MapCampaign(campaign);
    }

    public async Task<CouponResponse> CreateCouponAsync(
        CreateCouponRequest request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw new MarketingValidationException("Coupon request is required.");
        }

        if (request.CampaignId == Guid.Empty)
        {
            throw new MarketingValidationException("Campaign ID is required.");
        }

        _ = await GetCampaignAsync(request.CampaignId, cancellationToken);
        if (request.ExpiryDateUtc is not DateTime expiryDateUtc ||
            expiryDateUtc.Kind != DateTimeKind.Utc ||
            expiryDateUtc <= DateTime.UtcNow)
        {
            throw new MarketingValidationException("Coupon expiry must be a future UTC date and time.");
        }

        try
        {
            var coupon = new Coupon(request.Code, request.CampaignId, expiryDateUtc, request.MaximumUsageCount);
            await _couponRepository.AddAsync(coupon, cancellationToken);
            return MapCoupon(coupon);
        }
        catch (ArgumentException)
        {
            throw new MarketingValidationException("Coupon details are invalid.");
        }
    }

    public async Task<CouponResponse> GetCouponByCodeAsync(string code, CancellationToken cancellationToken)
    {
        var normalizedCode = NormalizeCouponCode(code);
        var coupon = await _couponRepository.GetByCodeAsync(normalizedCode, cancellationToken)
            ?? throw new CouponNotFoundException(normalizedCode);
        return MapCoupon(coupon);
    }

    public async Task<ApplyCouponResponse> ApplyCouponAsync(
        ApplyCouponRequest request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw new MarketingValidationException("Coupon application request is required.");
        }

        if (request.OrderAmount < 0)
        {
            throw new MarketingValidationException("Order amount cannot be negative.");
        }

        var normalizedCode = NormalizeCouponCode(request.CouponCode);
        var coupon = await _couponRepository.GetByCodeAsync(normalizedCode, cancellationToken)
            ?? throw new CouponNotFoundException(normalizedCode);
        var campaign = await GetCampaignAsync(coupon.CampaignId, cancellationToken);
        var utcNow = DateTime.UtcNow;

        if (!coupon.IsValidFor(campaign, utcNow))
        {
            throw new CouponNotApplicableException();
        }

        var activeDiscounts = campaign.Discounts.Where(discount => discount.IsActive).ToArray();
        if (activeDiscounts.Length == 0)
        {
            throw new CouponNotApplicableException();
        }

        var discountAmount = activeDiscounts
            .Select(discount => campaign.CalculateDiscount(discount, request.OrderAmount, utcNow))
            .Max();
        var finalPayableAmount = request.OrderAmount - discountAmount;
        if (discountAmount <= 0 || finalPayableAmount < 0)
        {
            throw new CouponNotApplicableException();
        }

        try
        {
            coupon.RegisterUsage(campaign, utcNow);
        }
        catch (InvalidOperationException)
        {
            throw new CouponNotApplicableException();
        }

        await _couponRepository.UpdateAsync(coupon, cancellationToken);
        return new ApplyCouponResponse
        {
            CouponCode = coupon.Code,
            OriginalOrderAmount = request.OrderAmount,
            DiscountAmount = discountAmount,
            FinalPayableAmount = finalPayableAmount
        };
    }

    private async Task<Campaign> GetCampaignAsync(Guid id, CancellationToken cancellationToken) =>
        await _campaignRepository.GetByIdAsync(id, cancellationToken)
        ?? throw new CampaignNotFoundException(id);

    private static string NormalizeCouponCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new MarketingValidationException("Coupon code is required.");
        }

        return code.Trim().ToUpperInvariant();
    }

    private static CampaignResponse MapCampaign(Campaign campaign) => new()
    {
        Id = campaign.Id,
        Name = campaign.Name,
        Description = campaign.Description,
        StartDateUtc = campaign.StartDateUtc,
        EndDateUtc = campaign.EndDateUtc,
        Status = campaign.Status,
        Discounts = campaign.Discounts.Select(MapDiscount).ToArray()
    };

    private static DiscountResponse MapDiscount(Discount discount) => new()
    {
        Id = discount.Id,
        CampaignId = discount.CampaignId,
        DiscountType = discount.DiscountType,
        Value = discount.Value,
        MinimumOrderAmount = discount.MinimumOrderAmount,
        MaximumDiscountAmount = discount.MaximumDiscountAmount,
        IsActive = discount.IsActive
    };

    private static CouponResponse MapCoupon(Coupon coupon) => new()
    {
        Id = coupon.Id,
        Code = coupon.Code,
        CampaignId = coupon.CampaignId,
        ExpiryDateUtc = coupon.ExpiryDateUtc,
        MaximumUsageCount = coupon.MaximumUsageCount,
        CurrentUsageCount = coupon.CurrentUsageCount,
        IsActive = coupon.IsActive
    };
}
