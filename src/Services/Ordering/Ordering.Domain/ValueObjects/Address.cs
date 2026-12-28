namespace Ordering.Domain.ValueObjects;

public sealed record Address
{
    public string FullName { get; }

    public string AddressLine { get; }

    public string City { get; }

    public string State { get; }

    public string Country { get; }

    public string PostalCode { get; }

    public Address(string fullName, string addressLine, string city, string state, string country, string postalCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullName);
        ArgumentException.ThrowIfNullOrWhiteSpace(addressLine);
        ArgumentException.ThrowIfNullOrWhiteSpace(city);
        ArgumentException.ThrowIfNullOrWhiteSpace(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(country);
        ArgumentException.ThrowIfNullOrWhiteSpace(postalCode);

        FullName = fullName;
        AddressLine = addressLine;
        City = city;
        State = state;
        Country = country;
        PostalCode = postalCode;
    }
}
