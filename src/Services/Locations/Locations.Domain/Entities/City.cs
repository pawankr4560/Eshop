namespace Locations.Domain.Entities;

public sealed class City
{
    public Guid Id { get; }

    public Guid StateId { get; }

    public string Name { get; }

    public bool IsActive { get; private set; }

    public DateTime CreatedAtUtc { get; }

    private City()
    {
        Name = string.Empty;
    }

    public City(Guid stateId, string name)
    {
        if (stateId == Guid.Empty)
        {
            throw new ArgumentException("A valid state ID is required.", nameof(stateId));
        }

        StateId = stateId;
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var trimmedName = name.Trim();
        if (trimmedName.Length > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(name), "Name cannot exceed 100 characters.");
        }

        Name = trimmedName;
        Id = Guid.NewGuid();
        IsActive = true;
        CreatedAtUtc = DateTime.UtcNow;
    }

    public void Activate()
    {
        if (IsActive)
        {
            throw new InvalidOperationException("The city is already active.");
        }

        IsActive = true;
    }

    public void Deactivate()
    {
        if (!IsActive)
        {
            throw new InvalidOperationException("The city is already inactive.");
        }

        IsActive = false;
    }
}
