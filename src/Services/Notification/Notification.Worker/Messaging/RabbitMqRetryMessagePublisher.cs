using Notification.Worker.Configuration;
using RabbitMQ.Client;

namespace Notification.Worker.Messaging;

internal sealed class RabbitMqRetryMessagePublisher(IChannel channel, RabbitMqOptions options)
    : IRetryMessagePublisher
{
    public async Task PublishRetryAsync(
        ReadOnlyMemory<byte> body,
        RetryMessageProperties originalProperties,
        int retryCount,
        CancellationToken cancellationToken)
    {
        var headers = originalProperties.Headers.ToDictionary(
            header => header.Key,
            header => header.Value,
            StringComparer.Ordinal);
        headers[OrderCreatedMessageHandler.RetryCountHeaderName] = retryCount;

        var properties = new BasicProperties
        {
            AppId = originalProperties.AppId,
            ContentEncoding = originalProperties.ContentEncoding,
            ContentType = originalProperties.ContentType,
            CorrelationId = originalProperties.CorrelationId,
            DeliveryMode = DeliveryModes.Persistent,
            Headers = headers,
            MessageId = originalProperties.MessageId,
            ReplyTo = originalProperties.ReplyTo,
            Type = originalProperties.Type
        };

        await channel.BasicPublishAsync(
            exchange: options.RetryExchangeName,
            routingKey: options.RetryRoutingKey,
            mandatory: false,
            basicProperties: properties,
            body: body,
            cancellationToken: cancellationToken);
    }
}
