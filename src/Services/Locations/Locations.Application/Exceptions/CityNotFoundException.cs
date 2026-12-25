namespace Locations.Application.Exceptions;

public sealed class CityNotFoundException : InvalidOperationException
{
    public CityNotFoundException(Guid id)
        : base($"City '{id}' was not found.")
    {
    }
}
