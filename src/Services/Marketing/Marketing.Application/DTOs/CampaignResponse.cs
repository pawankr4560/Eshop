using Marketing.Domain.Enums;

namespace Marketing.Application.DTOs;

public sealed class CampaignResponse
{
    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    public DateTime StartDateUtc { get; init; }

    public DateTime EndDateUtc { get; init; }

    public CampaignStatus Status { get; init; }

    public IReadOnlyCollection<DiscountResponse> Discounts { get; init; } = Array.Empty<DiscountResponse>();
}
