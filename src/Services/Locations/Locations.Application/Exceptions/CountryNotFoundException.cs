namespace Locations.Application.Exceptions;

public sealed class CountryNotFoundException : InvalidOperationException
{
    public CountryNotFoundException(Guid id)
        : base($"Country '{id}' was not found.")
    {
    }
}
