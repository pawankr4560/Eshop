namespace Locations.Application.Exceptions;

public sealed class StateNotFoundException : InvalidOperationException
{
    public StateNotFoundException(Guid id)
        : base($"State '{id}' was not found.")
    {
    }
}
