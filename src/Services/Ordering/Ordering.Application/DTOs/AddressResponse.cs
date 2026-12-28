namespace Ordering.Application.DTOs;

public sealed class AddressResponse
{
    public string FullName { get; init; } = string.Empty;

    public string AddressLine { get; init; } = string.Empty;

    public string City { get; init; } = string.Empty;

    public string State { get; init; } = string.Empty;

    public string Country { get; init; } = string.Empty;

    public string PostalCode { get; init; } = string.Empty;
}
