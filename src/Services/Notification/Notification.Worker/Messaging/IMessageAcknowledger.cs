namespace Notification.Worker.Messaging;

public interface IMessageAcknowledger
{
    Task AcknowledgeAsync(ulong deliveryTag, CancellationToken cancellationToken);

    Task RejectAsync(ulong deliveryTag, bool requeue, CancellationToken cancellationToken);
}
