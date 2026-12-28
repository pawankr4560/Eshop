using System.ComponentModel.DataAnnotations;

namespace Locations.Application.DTOs;

public sealed class CreateStateRequest
{
    [Required]
    public Guid CountryId { get; init; }

    [Required]
    [StringLength(100, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    [StringLength(10)]
    public string? Code { get; init; }
}
