using Inventory.Infrastructure.Saga;

namespace Inventory.Worker.Messaging;

public interface IInventorySagaResultPublisher
{
    Task PublishAsync(InventorySagaCommandResult result, CancellationToken cancellationToken);
}

public interface IInventorySagaRetryPublisher
{
    Task PublishRetryAsync(
        ReadOnlyMemory<byte> body,
        RetryMessageProperties originalProperties,
        string originalRoutingKey,
        int retryCount,
        CancellationToken cancellationToken);
}
