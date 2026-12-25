using System.ComponentModel.DataAnnotations;

namespace Marketing.Application.DTOs;

public sealed class CreateCampaignRequest
{
    [Required]
    [StringLength(200, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    [StringLength(2000)]
    public string Description { get; init; } = string.Empty;

    [Required]
    public DateTime? StartDateUtc { get; init; }

    [Required]
    public DateTime? EndDateUtc { get; init; }

    public IReadOnlyCollection<CreateDiscountRequest>? Discounts { get; init; } = Array.Empty<CreateDiscountRequest>();
}
