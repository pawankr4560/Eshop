namespace EShop.Contracts.Events;

public sealed record PaymentRefundFailedIntegrationEvent
{
    public const int CurrentSchemaVersion = 1;

    public Guid EventId { get; }
    public Guid OrderId { get; }
    public Guid PaymentAttemptId { get; }
    public decimal RefundAmount { get; }
    public string Currency { get; }
    public string FailureCode { get; }
    public string? FailureReason { get; }
    public DateTimeOffset OccurredAtUtc { get; }
    public int SchemaVersion { get; }

    public PaymentRefundFailedIntegrationEvent(
        Guid eventId,
        Guid orderId,
        Guid paymentAttemptId,
        decimal refundAmount,
        string currency,
        string failureCode,
        string? failureReason,
        DateTimeOffset occurredAtUtc,
        int schemaVersion = CurrentSchemaVersion)
    {
        SagaContractValidation.ValidateCommon(eventId, orderId, occurredAtUtc, schemaVersion);
        SagaContractValidation.RequireId(paymentAttemptId, nameof(paymentAttemptId));
        ArgumentException.ThrowIfNullOrWhiteSpace(failureCode);
        if (refundAmount <= 0)
            throw new ArgumentOutOfRangeException(nameof(refundAmount), "Refund amount must be greater than zero.");
        var normalizedCurrency = SagaContractValidation.NormalizeCurrency(currency, nameof(currency));

        EventId = eventId;
        OrderId = orderId;
        PaymentAttemptId = paymentAttemptId;
        RefundAmount = refundAmount;
        Currency = normalizedCurrency;
        FailureCode = failureCode;
        FailureReason = failureReason;
        OccurredAtUtc = occurredAtUtc;
        SchemaVersion = schemaVersion;
    }
}
