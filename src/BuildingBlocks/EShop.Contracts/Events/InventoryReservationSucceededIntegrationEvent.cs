namespace EShop.Contracts.Events;

/// <summary>Reports that an order's inventory reservation succeeded.</summary>
public sealed record InventoryReservationSucceededIntegrationEvent
{
    public const int CurrentSchemaVersion = 1;

    public Guid EventId { get; }
    public Guid OrderId { get; }
    public Guid ReservationId { get; }
    public DateTimeOffset OccurredAtUtc { get; }
    public int SchemaVersion { get; }

    public InventoryReservationSucceededIntegrationEvent(
        Guid eventId,
        Guid orderId,
        Guid reservationId,
        DateTimeOffset occurredAtUtc,
        int schemaVersion = CurrentSchemaVersion)
    {
        SagaContractValidation.ValidateCommon(eventId, orderId, occurredAtUtc, schemaVersion);
        SagaContractValidation.RequireId(reservationId, nameof(reservationId));
        EventId = eventId;
        OrderId = orderId;
        ReservationId = reservationId;
        OccurredAtUtc = occurredAtUtc;
        SchemaVersion = schemaVersion;
    }
}
