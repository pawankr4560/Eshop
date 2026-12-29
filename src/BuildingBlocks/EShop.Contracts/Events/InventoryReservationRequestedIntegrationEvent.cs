namespace EShop.Contracts.Events;

/// <summary>Requests an idempotent inventory reservation for an order.</summary>
/// <remarks>Each product ID must appear once; duplicate product IDs are rejected.</remarks>
public sealed record InventoryReservationRequestedIntegrationEvent
{
    public const int CurrentSchemaVersion = 1;

    public Guid EventId { get; }
    public Guid OrderId { get; }
    public Guid ReservationId { get; }
    public IReadOnlyList<InventoryReservationItem> Items { get; }
    public DateTimeOffset OccurredAtUtc { get; }
    public int SchemaVersion { get; }

    public InventoryReservationRequestedIntegrationEvent(
        Guid eventId,
        Guid orderId,
        Guid reservationId,
        IReadOnlyList<InventoryReservationItem> items,
        DateTimeOffset occurredAtUtc,
        int schemaVersion = CurrentSchemaVersion)
    {
        SagaContractValidation.ValidateCommon(eventId, orderId, occurredAtUtc, schemaVersion);
        SagaContractValidation.RequireId(reservationId, nameof(reservationId));
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count == 0 || items.Any(item => item is null))
        {
            throw new ArgumentException("Reservation items must not be empty or contain null items.", nameof(items));
        }
        if (items.Select(item => item.ProductId).Distinct().Count() != items.Count)
            throw new ArgumentException("Reservation items must not contain duplicate product IDs.", nameof(items));

        EventId = eventId;
        OrderId = orderId;
        ReservationId = reservationId;
        Items = Array.AsReadOnly(items.ToArray());
        OccurredAtUtc = occurredAtUtc;
        SchemaVersion = schemaVersion;
    }
}
