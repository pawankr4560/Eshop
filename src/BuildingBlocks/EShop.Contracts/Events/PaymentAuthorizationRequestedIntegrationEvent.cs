namespace EShop.Contracts.Events;

public sealed record PaymentAuthorizationRequestedIntegrationEvent
{
    public const int CurrentSchemaVersion = 1;

    public Guid EventId { get; }
    public Guid OrderId { get; }
    public Guid PaymentAttemptId { get; }
    public decimal Amount { get; }
    public string Currency { get; }
    public DateTimeOffset OccurredAtUtc { get; }
    public int SchemaVersion { get; }

    public PaymentAuthorizationRequestedIntegrationEvent(
        Guid eventId,
        Guid orderId,
        Guid paymentAttemptId,
        decimal amount,
        string currency,
        DateTimeOffset occurredAtUtc,
        int schemaVersion = CurrentSchemaVersion)
    {
        SagaContractValidation.ValidateCommon(eventId, orderId, occurredAtUtc, schemaVersion);
        SagaContractValidation.RequireId(paymentAttemptId, nameof(paymentAttemptId));
        if (amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be greater than zero.");
        var normalizedCurrency = SagaContractValidation.NormalizeCurrency(currency, nameof(currency));

        EventId = eventId;
        OrderId = orderId;
        PaymentAttemptId = paymentAttemptId;
        Amount = amount;
        Currency = normalizedCurrency;
        OccurredAtUtc = occurredAtUtc;
        SchemaVersion = schemaVersion;
    }
}
