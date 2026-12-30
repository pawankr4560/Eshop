namespace EShop.Contracts.Events;

/// <summary>Identifies a product quantity to reserve from Inventory.</summary>
public sealed record InventoryReservationItem
{
    public int ProductId { get; }
    public int Quantity { get; }

    public InventoryReservationItem(int productId, int quantity)
    {
        if (productId <= 0)
            throw new ArgumentOutOfRangeException(nameof(productId), "Product ID must be greater than zero.");
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be greater than zero.");

        ProductId = productId;
        Quantity = quantity;
    }
}
