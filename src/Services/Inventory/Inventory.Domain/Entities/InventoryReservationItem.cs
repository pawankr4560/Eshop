namespace Inventory.Domain.Entities;

public sealed class InventoryReservationItem
{
    private InventoryReservationItem()
    {
    }

    internal InventoryReservationItem(Guid reservationId, int productId, int quantity)
    {
        if (reservationId == Guid.Empty)
            throw new ArgumentException("Reservation ID is required.", nameof(reservationId));
        if (productId <= 0)
            throw new ArgumentOutOfRangeException(nameof(productId), "Product ID must be greater than zero.");
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be greater than zero.");

        ReservationId = reservationId;
        ProductId = productId;
        Quantity = quantity;
    }

    public Guid ReservationId { get; private set; }

    public int ProductId { get; private set; }

    public int Quantity { get; private set; }
}
