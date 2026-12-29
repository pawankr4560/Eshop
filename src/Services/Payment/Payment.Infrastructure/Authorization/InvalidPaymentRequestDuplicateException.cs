namespace Payment.Infrastructure.Authorization;

public sealed class InvalidPaymentRequestDuplicateException : InvalidOperationException
{
    public InvalidPaymentRequestDuplicateException(Guid eventId)
        : base($"Payment request EventId '{eventId}' was already used with different request details.")
    {
        EventId = eventId;
    }

    public Guid EventId { get; }
}
