using System.ComponentModel.DataAnnotations;

namespace Locations.Application.DTOs;

public sealed class CreateCityRequest
{
    [Required]
    public Guid StateId { get; init; }

    [Required]
    [StringLength(100, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;
}
