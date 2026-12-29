namespace EShop.Contracts.Events;

/// <summary>Reports a business failure while reserving inventory for an order.</summary>
public sealed record InventoryReservationFailedIntegrationEvent
{
    public const int CurrentSchemaVersion = 1;

    public Guid EventId { get; }
    public Guid OrderId { get; }
    public Guid ReservationId { get; }
    public string FailureCode { get; }
    public string? FailureReason { get; }
    public DateTimeOffset OccurredAtUtc { get; }
    public int SchemaVersion { get; }

    public InventoryReservationFailedIntegrationEvent(
        Guid eventId,
        Guid orderId,
        Guid reservationId,
        string failureCode,
        string? failureReason,
        DateTimeOffset occurredAtUtc,
        int schemaVersion = CurrentSchemaVersion)
    {
        SagaContractValidation.ValidateCommon(eventId, orderId, occurredAtUtc, schemaVersion);
        SagaContractValidation.RequireId(reservationId, nameof(reservationId));
        ArgumentException.ThrowIfNullOrWhiteSpace(failureCode);
        EventId = eventId;
        OrderId = orderId;
        ReservationId = reservationId;
        FailureCode = failureCode;
        FailureReason = failureReason;
        OccurredAtUtc = occurredAtUtc;
        SchemaVersion = schemaVersion;
    }
}
