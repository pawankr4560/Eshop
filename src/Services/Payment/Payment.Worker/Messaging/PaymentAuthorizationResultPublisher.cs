using System.Text;
using Microsoft.Extensions.Options;
using Payment.Infrastructure.Authorization;
using Payment.Worker.Configuration;
using RabbitMQ.Client;

namespace Payment.Worker.Messaging;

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

internal sealed class RabbitMqPaymentPublishTransport(IChannel channel) : IConfirmedRabbitMqPublishTransport
{
    public async Task PublishAsync(
        string exchange,
        string routingKey,
        bool mandatory,
        BasicProperties properties,
        ReadOnlyMemory<byte> body,
        CancellationToken cancellationToken)
    {
        // RabbitMQ.Client 7.3.1 confirmation tracking reports publisher nacks and mandatory returns
        // as PublishException from this awaited publish operation.
        await channel.BasicPublishAsync(exchange, routingKey, mandatory, properties, body, cancellationToken);
    }
}

public interface IPaymentAuthorizationResultPublisher
{
    Task PublishAsync(PaymentAuthorizationProcessingResult result, CancellationToken cancellationToken);
}

public sealed class PaymentAuthorizationResultPublisher(
    IConfirmedRabbitMqPublishTransport transport,
    IOptions<RabbitMqOptions> options) : IPaymentAuthorizationResultPublisher
{
    private readonly RabbitMqOptions _options = options.Value;

    public Task PublishAsync(PaymentAuthorizationProcessingResult result, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(result);
        var properties = new BasicProperties
        {
            ContentType = "application/json",
            ContentEncoding = "utf-8",
            DeliveryMode = DeliveryModes.Persistent,
            Type = result.EventType
        };

        return transport.PublishAsync(
            exchange: _options.ExchangeName,
            routingKey: result.RoutingKey,
            mandatory: true,
            properties: properties,
            body: Encoding.UTF8.GetBytes(result.Payload),
            cancellationToken: cancellationToken);
    }
}

internal sealed class RabbitMqPaymentRetryMessagePublisher(IChannel channel, RabbitMqOptions options)
    : IPaymentRetryMessagePublisher
{
    public async Task PublishRetryAsync(
        ReadOnlyMemory<byte> body,
        PaymentRetryMessageProperties originalProperties,
        string originalRoutingKey,
        int retryCount,
        CancellationToken cancellationToken)
    {
        var headers = originalProperties.Headers.ToDictionary(
            header => header.Key,
            header => header.Value,
            StringComparer.Ordinal);
        headers[PaymentRequestMessageHandler.RetryCountHeaderName] = retryCount;
        headers[PaymentRequestMessageHandler.OriginalRoutingKeyHeaderName] = originalRoutingKey;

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
