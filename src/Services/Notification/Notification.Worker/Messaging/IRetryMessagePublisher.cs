namespace Notification.Worker.Messaging;

public interface IRetryMessagePublisher
{
    Task PublishRetryAsync(
        ReadOnlyMemory<byte> body,
        RetryMessageProperties originalProperties,
        int retryCount,
        CancellationToken cancellationToken);
}

public sealed record RetryMessageProperties(
    string? ContentType,
    string? ContentEncoding,
    string? CorrelationId,
    string? MessageId,
    string? Type,
    string? AppId,
    string? ReplyTo,
    IReadOnlyDictionary<string, object?> Headers);
