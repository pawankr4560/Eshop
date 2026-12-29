using System.Text;
using Inventory.Infrastructure.Saga;
using Inventory.Worker.Configuration;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace Inventory.Worker.Messaging;

public interface IConfirmedRabbitMqPublishTransport
{
    Task PublishAsync(
        string exchange,
        string routingKey,
        bool mandatory,
        BasicProperties properties,
        ReadOnlyMemory<byte> body,
        CancellationToken cancellationToken);
}

internal sealed class RabbitMqInventoryPublishTransport(IChannel channel) : IConfirmedRabbitMqPublishTransport
{
    public async Task PublishAsync(
        string exchange,
        string routingKey,
        bool mandatory,
        BasicProperties properties,
        ReadOnlyMemory<byte> body,
        CancellationToken cancellationToken)
    {
        // RabbitMQ.Client 7.3.1 correlates Basic.Return and publisher confirms to this publish
        // and throws PublishException for a returned mandatory message or a broker nack.
        await channel.BasicPublishAsync(
            exchange,
            routingKey,
            mandatory,
            properties,
            body,
            cancellationToken);
    }
}

public sealed class RabbitMqInventorySagaResultPublisher(
    IConfirmedRabbitMqPublishTransport transport,
    RabbitMqOptions options) : IInventorySagaResultPublisher
{
    public async Task PublishAsync(InventorySagaCommandResult result, CancellationToken cancellationToken)
    {
        var properties = new BasicProperties
        {
            ContentType = "application/json",
            ContentEncoding = "utf-8",
            DeliveryMode = DeliveryModes.Persistent,
            Type = result.EventType,
            MessageId = Guid.NewGuid().ToString("D")
        };

        await transport.PublishAsync(
            exchange: options.ExchangeName,
            routingKey: result.RoutingKey,
            mandatory: true,
            properties: properties,
            body: Encoding.UTF8.GetBytes(result.Payload),
            cancellationToken: cancellationToken);
    }
}

internal sealed class RabbitMqInventorySagaRetryPublisher(
    IChannel channel,
    RabbitMqOptions options) : IInventorySagaRetryPublisher
{
    public async Task PublishRetryAsync(
        ReadOnlyMemory<byte> body,
        RetryMessageProperties originalProperties,
        string originalRoutingKey,
        int retryCount,
        CancellationToken cancellationToken)
    {
        var headers = originalProperties.Headers.ToDictionary(
            header => header.Key,
            header => header.Value,
            StringComparer.Ordinal);
        headers[OrderCreatedMessageHandler.RetryCountHeaderName] = retryCount;
        headers[InventorySagaCommandMessageHandler.OriginalRoutingKeyHeaderName] = originalRoutingKey;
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
            routingKey: options.SagaRetryRoutingKey,
            mandatory: false,
            basicProperties: properties,
            body: body,
            cancellationToken: cancellationToken);
    }
}
