using System.ComponentModel.DataAnnotations;

namespace Marketing.Application.DTOs;

public sealed class CreateCouponRequest
{
    [Required]
    [StringLength(50, MinimumLength = 1)]
    public string Code { get; init; } = string.Empty;

    public Guid CampaignId { get; init; }

    [Required]
    public DateTime? ExpiryDateUtc { get; init; }

    [Range(1, int.MaxValue)]
    public int MaximumUsageCount { get; init; }
}
