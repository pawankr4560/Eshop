using System.Globalization;

namespace Payment.Infrastructure.Data.Entities;

public sealed class PaymentRequestReceipt
{
    private PaymentRequestReceipt()
    {
        Currency = string.Empty;
    }

    public PaymentRequestReceipt(
        Guid eventId,
        Guid orderId,
        Guid paymentAttemptId,
        decimal amount,
        string currency,
        DateTimeOffset occurredAtUtc,
        int schemaVersion,
        DateTimeOffset receivedAtUtc)
    {
        RequireId(eventId, nameof(eventId));
        RequireId(orderId, nameof(orderId));
        RequireId(paymentAttemptId, nameof(paymentAttemptId));
        if (amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount), "Payment amount must be greater than zero.");
        ArgumentException.ThrowIfNullOrWhiteSpace(currency);
        var normalizedCurrency = currency.Trim().ToUpper(CultureInfo.InvariantCulture);
        if (normalizedCurrency.Length != 3 || normalizedCurrency.Any(character => !char.IsAsciiLetter(character)))
            throw new ArgumentException("Currency must be a three-letter ISO currency code.", nameof(currency));
        RequireUtc(occurredAtUtc, nameof(occurredAtUtc));
        if (schemaVersion <= 0)
            throw new ArgumentOutOfRangeException(nameof(schemaVersion), "Schema version must be positive.");
        RequireUtc(receivedAtUtc, nameof(receivedAtUtc));

        EventId = eventId;
        OrderId = orderId;
        PaymentAttemptId = paymentAttemptId;
        Amount = amount;
        Currency = normalizedCurrency;
        OccurredAtUtc = occurredAtUtc;
        SchemaVersion = schemaVersion;
        ProcessingStatus = PaymentRequestProcessingStatus.Received;
        ReceivedAtUtc = receivedAtUtc;
    }

    public Guid EventId { get; private set; }

    public Guid OrderId { get; private set; }

    public Guid PaymentAttemptId { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; }

    public DateTimeOffset OccurredAtUtc { get; private set; }

    public int SchemaVersion { get; private set; }

    public PaymentRequestProcessingStatus ProcessingStatus { get; private set; }

    public string? ResultEventType { get; private set; }

    public string? ResultPayload { get; private set; }

    public string? ResultRoutingKey { get; private set; }

    public DateTimeOffset ReceivedAtUtc { get; private set; }

    public DateTimeOffset? ProcessedAtUtc { get; private set; }

    public void StoreResult(
        string resultEventType,
        string resultPayload,
        string resultRoutingKey,
        DateTimeOffset processedAtUtc)
    {
        if (ProcessingStatus == PaymentRequestProcessingStatus.Processed)
            throw new InvalidOperationException("The payment request receipt already has a result.");
        ArgumentException.ThrowIfNullOrWhiteSpace(resultEventType);
        ArgumentException.ThrowIfNullOrWhiteSpace(resultPayload);
        ArgumentException.ThrowIfNullOrWhiteSpace(resultRoutingKey);
        RequireUtc(processedAtUtc, nameof(processedAtUtc));
        if (processedAtUtc < ReceivedAtUtc)
            throw new ArgumentOutOfRangeException(nameof(processedAtUtc), "Processing time cannot precede receipt time.");

        ResultEventType = resultEventType;
        ResultPayload = resultPayload;
        ResultRoutingKey = resultRoutingKey;
        ProcessedAtUtc = processedAtUtc;
        ProcessingStatus = PaymentRequestProcessingStatus.Processed;
    }

    private static void RequireId(Guid value, string parameterName)
    {
        if (value == Guid.Empty)
            throw new ArgumentException("Identifier is required.", parameterName);
    }

    private static void RequireUtc(DateTimeOffset value, string parameterName)
    {
        if (value.Offset != TimeSpan.Zero)
            throw new ArgumentException("Timestamp must use UTC (offset zero).", parameterName);
    }
}
