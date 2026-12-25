using System.ComponentModel.DataAnnotations;

namespace Locations.Application.DTOs;

public sealed class CreateCountryRequest
{
    [Required]
    [StringLength(100, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    [Required]
    [StringLength(2, MinimumLength = 2)]
    public string ISO2Code { get; init; } = string.Empty;
}
