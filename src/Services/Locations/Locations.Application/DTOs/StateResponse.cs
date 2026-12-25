namespace Locations.Application.DTOs;

public sealed class StateResponse
{
    public Guid Id { get; init; }

    public Guid CountryId { get; init; }

    public string Name { get; init; } = string.Empty;

    public string? Code { get; init; }

    public bool IsActive { get; init; }
}
