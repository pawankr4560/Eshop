using RabbitMQ.Client;

namespace Notification.Worker.Messaging;

internal sealed class RabbitMqMessageAcknowledger(IChannel channel) : IMessageAcknowledger
{
    public async Task AcknowledgeAsync(ulong deliveryTag, CancellationToken cancellationToken) =>
        await channel.BasicAckAsync(deliveryTag, multiple: false, cancellationToken);

    public async Task RejectAsync(ulong deliveryTag, bool requeue, CancellationToken cancellationToken) =>
        await channel.BasicNackAsync(deliveryTag, multiple: false, requeue, cancellationToken);
}
