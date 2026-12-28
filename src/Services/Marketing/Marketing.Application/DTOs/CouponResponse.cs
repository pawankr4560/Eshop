namespace Marketing.Application.DTOs;

public sealed class CouponResponse
{
    public Guid Id { get; init; }

    public string Code { get; init; } = string.Empty;

    public Guid CampaignId { get; init; }

    public DateTime ExpiryDateUtc { get; init; }

    public int MaximumUsageCount { get; init; }

    public int CurrentUsageCount { get; init; }

    public bool IsActive { get; init; }
}
