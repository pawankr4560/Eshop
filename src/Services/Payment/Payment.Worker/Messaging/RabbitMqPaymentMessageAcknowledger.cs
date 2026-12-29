using RabbitMQ.Client;

namespace Payment.Worker.Messaging;

internal sealed class RabbitMqPaymentMessageAcknowledger(IChannel channel) : IPaymentMessageAcknowledger
{
    public async Task AcknowledgeAsync(ulong deliveryTag, CancellationToken cancellationToken) =>
        await channel.BasicAckAsync(deliveryTag, multiple: false, cancellationToken);

    public async Task RejectAsync(ulong deliveryTag, bool requeue, CancellationToken cancellationToken) =>
        await channel.BasicNackAsync(deliveryTag, multiple: false, requeue, cancellationToken);
}
