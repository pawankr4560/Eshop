using Marketing.Application.DTOs;

namespace Marketing.Application.Services;

public interface IMarketingService
{
    Task<CampaignResponse> CreateCampaignAsync(CreateCampaignRequest request, CancellationToken cancellationToken);

    Task<CampaignResponse> GetCampaignByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyCollection<CampaignResponse>> GetCampaignsAsync(CancellationToken cancellationToken);

    Task<CampaignResponse> ActivateCampaignAsync(Guid id, CancellationToken cancellationToken);

    Task<CampaignResponse> DeactivateCampaignAsync(Guid id, CancellationToken cancellationToken);

    Task<CouponResponse> CreateCouponAsync(CreateCouponRequest request, CancellationToken cancellationToken);

    Task<CouponResponse> GetCouponByCodeAsync(string code, CancellationToken cancellationToken);

    Task<ApplyCouponResponse> ApplyCouponAsync(ApplyCouponRequest request, CancellationToken cancellationToken);
}
