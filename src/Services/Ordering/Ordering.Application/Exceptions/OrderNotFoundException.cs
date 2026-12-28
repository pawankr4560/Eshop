namespace Ordering.Application.Exceptions;

public sealed class OrderNotFoundException : InvalidOperationException
{
    public OrderNotFoundException(Guid orderId)
        : base($"Order '{orderId}' was not found.")
    {
    }
}
