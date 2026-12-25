using Marketing.Domain.Enums;

namespace Marketing.Application.DTOs;

public sealed class DiscountResponse
{
    public Guid Id { get; init; }

    public Guid CampaignId { get; init; }

    public DiscountType DiscountType { get; init; }

    public decimal Value { get; init; }

    public decimal MinimumOrderAmount { get; init; }

    public decimal? MaximumDiscountAmount { get; init; }

    public bool IsActive { get; init; }
}
