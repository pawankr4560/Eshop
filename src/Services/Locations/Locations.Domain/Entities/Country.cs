namespace Locations.Domain.Entities;

public sealed class Country
{
    public Guid Id { get; }

    public string Name { get; }

    public string ISO2Code { get; }

    public bool IsActive { get; private set; }

    public DateTime CreatedAtUtc { get; }

    private Country()
    {
        Name = string.Empty;
        ISO2Code = string.Empty;
    }

    public Country(string name, string iso2Code)
    {
        Name = ValidateAndTrimName(name, nameof(name));
        ISO2Code = NormalizeAndValidateIso2Code(iso2Code);
        Id = Guid.NewGuid();
        IsActive = true;
        CreatedAtUtc = DateTime.UtcNow;
    }

    public void Activate()
    {
        if (IsActive)
        {
            throw new InvalidOperationException("The country is already active.");
        }

        IsActive = true;
    }

    public void Deactivate()
    {
        if (!IsActive)
        {
            throw new InvalidOperationException("The country is already inactive.");
        }

        IsActive = false;
    }

    private static string NormalizeAndValidateIso2Code(string iso2Code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(iso2Code);
        var normalizedCode = iso2Code.Trim().ToUpperInvariant();
        if (normalizedCode.Length != 2 || normalizedCode.Any(character => character is < 'A' or > 'Z'))
        {
            throw new ArgumentException("ISO2 code must contain exactly two English letters.", nameof(iso2Code));
        }

        return normalizedCode;
    }

    private static string ValidateAndTrimName(string name, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var trimmedName = name.Trim();
        if (trimmedName.Length > 100)
        {
            throw new ArgumentOutOfRangeException(parameterName, "Name cannot exceed 100 characters.");
        }

        return trimmedName;
    }
}
