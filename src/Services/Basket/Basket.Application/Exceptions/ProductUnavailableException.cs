namespace Basket.Application.Exceptions;

public sealed class ProductUnavailableException : InvalidOperationException
{
    public ProductUnavailableException(int productId)
        : base($"Product '{productId}' is unavailable.")
    {
    }
}
