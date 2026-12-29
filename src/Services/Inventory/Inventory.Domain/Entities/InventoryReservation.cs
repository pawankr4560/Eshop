using Inventory.Domain.Enums;

namespace Inventory.Domain.Entities;

public sealed class InventoryReservation
{
    private readonly List<InventoryReservationItem> _items = [];
    private readonly IReadOnlyCollection<InventoryReservationItem> _readOnlyItems;

    private InventoryReservation()
    {
        _readOnlyItems = _items.AsReadOnly();
    }

    private InventoryReservation(
        Guid reservationId,
        Guid orderId,
        IEnumerable<(int ProductId, int Quantity)> items,
        DateTimeOffset nowUtc)
    {
        if (reservationId == Guid.Empty)
            throw new ArgumentException("Reservation ID is required.", nameof(reservationId));
        if (orderId == Guid.Empty)
            throw new ArgumentException("Order ID is required.", nameof(orderId));
        ArgumentNullException.ThrowIfNull(items);
        ValidateUtc(nowUtc, nameof(nowUtc));

        var requestedItems = items.ToArray();
        if (requestedItems.Length == 0)
            throw new ArgumentException("A reservation must contain at least one item.", nameof(items));
        if (requestedItems.Any(item => item.ProductId <= 0 || item.Quantity <= 0))
            throw new ArgumentException("Reservation items must have positive product IDs and quantities.", nameof(items));
        if (requestedItems.Select(item => item.ProductId).Distinct().Count() != requestedItems.Length)
            throw new ArgumentException("Reservation items must not contain duplicate product IDs.", nameof(items));

        ReservationId = reservationId;
        OrderId = orderId;
        Status = InventoryReservationStatus.Reserved;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
        _items.AddRange(requestedItems.Select(item =>
            new InventoryReservationItem(reservationId, item.ProductId, item.Quantity)));
        _readOnlyItems = _items.AsReadOnly();
    }

    public Guid ReservationId { get; private set; }

    public Guid OrderId { get; private set; }

    public InventoryReservationStatus Status { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public IReadOnlyCollection<InventoryReservationItem> Items => _readOnlyItems;

    /// <summary>Application-managed optimistic concurrency version.</summary>
    public long Version { get; private set; }

    public static InventoryReservation Create(
        Guid reservationId,
        Guid orderId,
        IEnumerable<(int ProductId, int Quantity)> items,
        DateTimeOffset nowUtc) =>
        new(reservationId, orderId, items, nowUtc);

    public void Release(DateTimeOffset nowUtc)
    {
        ValidateUpdateTimestamp(nowUtc, nameof(nowUtc));
        if (Status != InventoryReservationStatus.Reserved)
            throw new InvalidOperationException("Only a reserved inventory reservation can be released.");

        Status = InventoryReservationStatus.Released;
        UpdatedAtUtc = nowUtc;
        Version = checked(Version + 1);
    }

    private static void ValidateUtc(DateTimeOffset value, string parameterName)
    {
        if (value.Offset != TimeSpan.Zero)
            throw new ArgumentException("Timestamp must use UTC (offset zero).", parameterName);
    }

    private void ValidateUpdateTimestamp(DateTimeOffset nowUtc, string parameterName)
    {
        ValidateUtc(nowUtc, parameterName);
        if (nowUtc < CreatedAtUtc || nowUtc < UpdatedAtUtc)
            throw new ArgumentOutOfRangeException(parameterName, "Update timestamp cannot be earlier than the reservation's creation or previous update time.");
    }
}
