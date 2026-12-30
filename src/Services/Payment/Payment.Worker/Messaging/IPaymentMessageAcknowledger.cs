namespace Payment.Worker.Messaging;

public interface IPaymentMessageAcknowledger
{
    Task AcknowledgeAsync(ulong deliveryTag, CancellationToken cancellationToken);

    Task RejectAsync(ulong deliveryTag, bool requeue, CancellationToken cancellationToken);
}

public sealed record PaymentRetryMessageProperties(
    string? ContentType,
    string? ContentEncoding,
    string? CorrelationId,
    string? MessageId,
    string? Type,
    string? AppId,
    string? ReplyTo,
    IReadOnlyDictionary<string, object?> Headers);

public interface IPaymentRetryMessagePublisher
{
    Task PublishRetryAsync(
        ReadOnlyMemory<byte> body,
        PaymentRetryMessageProperties originalProperties,
        string originalRoutingKey,
        int retryCount,
        CancellationToken cancellationToken);
}
