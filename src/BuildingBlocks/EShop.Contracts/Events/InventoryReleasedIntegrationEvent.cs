namespace EShop.Contracts.Events;

/// <summary>Reports that an inventory reservation was released.</summary>
public sealed record InventoryReleasedIntegrationEvent
{
    public const int CurrentSchemaVersion = 1;

    public Guid EventId { get; }
    public Guid OrderId { get; }
    public Guid ReservationId { get; }
    public DateTimeOffset OccurredAtUtc { get; }
    public int SchemaVersion { get; }

    public InventoryReleasedIntegrationEvent(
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
