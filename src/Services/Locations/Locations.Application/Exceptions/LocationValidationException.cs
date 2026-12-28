namespace Locations.Application.Exceptions;

public sealed class LocationValidationException : ArgumentException
{
    public LocationValidationException(string message)
        : base(message)
    {
    }
}
