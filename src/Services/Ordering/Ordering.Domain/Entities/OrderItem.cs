namespace Ordering.Domain.Entities;

public sealed class OrderItem
{
    public int ProductId { get; }

    public string ProductName { get; }

    public decimal UnitPrice { get; }

    public int Quantity { get; }

    public decimal LineTotal => checked(UnitPrice * Quantity);

    public OrderItem(int productId, string productName, decimal unitPrice, int quantity)
    {
        if (productId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(productId), "Product ID must be positive.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(productName);

        if (unitPrice <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(unitPrice), "Unit price must be greater than zero.");
        }

        if (quantity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be greater than zero.");
        }

        ProductId = productId;
        ProductName = productName;
        UnitPrice = unitPrice;
        Quantity = quantity;

        _ = LineTotal;
    }
}
