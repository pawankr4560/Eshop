namespace EShop.Contracts.Events;

/// <summary>Requests release of a previously reserved order's inventory.</summary>
public sealed record InventoryReleaseRequestedIntegrationEvent
{
    public const int CurrentSchemaVersion = 1;

    public Guid EventId { get; }
    public Guid OrderId { get; }
    public Guid ReservationId { get; }
    public string Reason { get; }
    public DateTimeOffset OccurredAtUtc { get; }
    public int SchemaVersion { get; }

    public InventoryReleaseRequestedIntegrationEvent(
        Guid eventId,
        Guid orderId,
        Guid reservationId,
        string reason,
        DateTimeOffset occurredAtUtc,
        int schemaVersion = CurrentSchemaVersion)
    {
        SagaContractValidation.ValidateCommon(eventId, orderId, occurredAtUtc, schemaVersion);
        SagaContractValidation.RequireId(reservationId, nameof(reservationId));
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        EventId = eventId;
        OrderId = orderId;
        ReservationId = reservationId;
        Reason = reason;
        OccurredAtUtc = occurredAtUtc;
        SchemaVersion = schemaVersion;
    }
}
