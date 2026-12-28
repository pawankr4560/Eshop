namespace Locations.Application.DTOs;

public sealed class CityResponse
{
    public Guid Id { get; init; }

    public Guid StateId { get; init; }

    public string Name { get; init; } = string.Empty;

    public bool IsActive { get; init; }
}
