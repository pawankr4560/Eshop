namespace Basket.Application.Exceptions;

public sealed class ProductNotFoundException : InvalidOperationException
{
    public ProductNotFoundException(int productId)
        : base($"Product '{productId}' was not found.")
    {
    }
}
