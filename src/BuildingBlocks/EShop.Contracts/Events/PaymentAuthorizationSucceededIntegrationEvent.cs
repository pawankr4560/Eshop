namespace EShop.Contracts.Events;

public sealed record PaymentAuthorizationSucceededIntegrationEvent
{
    public const int CurrentSchemaVersion = 1;

    public Guid EventId { get; }
    public Guid OrderId { get; }
    public Guid PaymentAttemptId { get; }
    public decimal AuthorizedAmount { get; }
    public string Currency { get; }
    public DateTimeOffset OccurredAtUtc { get; }
    public int SchemaVersion { get; }

    public PaymentAuthorizationSucceededIntegrationEvent(
        Guid eventId,
        Guid orderId,
        Guid paymentAttemptId,
        decimal authorizedAmount,
        string currency,
        DateTimeOffset occurredAtUtc,
        int schemaVersion = CurrentSchemaVersion)
    {
        SagaContractValidation.ValidateCommon(eventId, orderId, occurredAtUtc, schemaVersion);
        SagaContractValidation.RequireId(paymentAttemptId, nameof(paymentAttemptId));
        if (authorizedAmount <= 0)
            throw new ArgumentOutOfRangeException(nameof(authorizedAmount), "Authorized amount must be greater than zero.");
        var normalizedCurrency = SagaContractValidation.NormalizeCurrency(currency, nameof(currency));

        EventId = eventId;
        OrderId = orderId;
        PaymentAttemptId = paymentAttemptId;
        AuthorizedAmount = authorizedAmount;
        Currency = normalizedCurrency;
        OccurredAtUtc = occurredAtUtc;
        SchemaVersion = schemaVersion;
    }
}
