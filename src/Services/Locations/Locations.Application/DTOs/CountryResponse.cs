namespace Locations.Application.DTOs;

public sealed class CountryResponse
{
    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public string ISO2Code { get; init; } = string.Empty;

    public bool IsActive { get; init; }
}
