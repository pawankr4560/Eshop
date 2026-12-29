namespace EShop.Contracts.Events;

public sealed record PaymentAuthorizationFailedIntegrationEvent
{
    public const int CurrentSchemaVersion = 1;

    public Guid EventId { get; }
    public Guid OrderId { get; }
    public Guid PaymentAttemptId { get; }
    public string FailureCode { get; }
    public string? FailureReason { get; }
    public DateTimeOffset OccurredAtUtc { get; }
    public int SchemaVersion { get; }

    public PaymentAuthorizationFailedIntegrationEvent(
        Guid eventId,
        Guid orderId,
        Guid paymentAttemptId,
        string failureCode,
        string? failureReason,
        DateTimeOffset occurredAtUtc,
        int schemaVersion = CurrentSchemaVersion)
    {
        SagaContractValidation.ValidateCommon(eventId, orderId, occurredAtUtc, schemaVersion);
        SagaContractValidation.RequireId(paymentAttemptId, nameof(paymentAttemptId));
        ArgumentException.ThrowIfNullOrWhiteSpace(failureCode);

        EventId = eventId;
        OrderId = orderId;
        PaymentAttemptId = paymentAttemptId;
        FailureCode = failureCode;
        FailureReason = failureReason;
        OccurredAtUtc = occurredAtUtc;
        SchemaVersion = schemaVersion;
    }
}
