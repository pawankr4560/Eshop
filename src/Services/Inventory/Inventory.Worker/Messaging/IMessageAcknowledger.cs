namespace Inventory.Worker.Messaging;

public interface IMessageAcknowledger
{
    Task AcknowledgeAsync(ulong deliveryTag, CancellationToken cancellationToken);

    Task RejectAsync(ulong deliveryTag, bool requeue, CancellationToken cancellationToken);
}

public interface IRetryMessagePublisher
{
    Task PublishRetryAsync(
        ReadOnlyMemory<byte> body,
        RetryMessageProperties originalProperties,
        int retryCount,
        CancellationToken cancellationToken);
}

public interface IOrderCreatedEventProcessor
{
    Task ProcessAsync(
        EShop.Contracts.Events.OrderCreatedIntegrationEvent integrationEvent,
        int attemptNumber,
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
