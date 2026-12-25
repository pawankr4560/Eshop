namespace Ordering.Application.Exceptions;

public sealed class InsufficientStockException : InvalidOperationException
{
    public InsufficientStockException(int productId)
        : base($"Product '{productId}' does not have sufficient stock.")
    {
    }
}
