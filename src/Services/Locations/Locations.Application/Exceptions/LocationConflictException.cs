namespace Locations.Application.Exceptions;

public sealed class LocationConflictException : InvalidOperationException
{
    public LocationConflictException(string message)
        : base(message)
    {
    }
}
