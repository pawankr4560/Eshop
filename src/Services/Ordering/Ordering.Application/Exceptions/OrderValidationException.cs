namespace Ordering.Application.Exceptions;

public sealed class OrderValidationException : ArgumentException
{
    public OrderValidationException(string message)
        : base(message)
    {
    }
}
