namespace Locations.Domain.Entities;

public sealed class State
{
    public Guid Id { get; }

    public Guid CountryId { get; }

    public string Name { get; }

    public string? Code { get; }

    public bool IsActive { get; private set; }

    public DateTime CreatedAtUtc { get; }

    private State()
    {
        Name = string.Empty;
    }

    public State(Guid countryId, string name, string? code = null)
    {
        if (countryId == Guid.Empty)
        {
            throw new ArgumentException("A valid country ID is required.", nameof(countryId));
        }

        CountryId = countryId;
        Name = ValidateAndTrimName(name);
        Code = NormalizeAndValidateCode(code);
        Id = Guid.NewGuid();
        IsActive = true;
        CreatedAtUtc = DateTime.UtcNow;
    }

    public void Activate()
    {
        if (IsActive)
        {
            throw new InvalidOperationException("The state is already active.");
        }

        IsActive = true;
    }

    public void Deactivate()
    {
        if (!IsActive)
        {
            throw new InvalidOperationException("The state is already inactive.");
        }

        IsActive = false;
    }

    private static string ValidateAndTrimName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var trimmedName = name.Trim();
        if (trimmedName.Length > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(name), "Name cannot exceed 100 characters.");
        }

        return trimmedName;
    }

    private static string? NormalizeAndValidateCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        var trimmedCode = code.Trim();
        if (trimmedCode.Length > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(code), "State code cannot exceed 10 characters.");
        }

        return trimmedCode;
    }
}
