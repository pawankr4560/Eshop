using System.Text.Json;
using EShop.Contracts.Events;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Ordering.Infrastructure.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Ordering.Infrastructure.Messaging;

public sealed class InventoryReservationResultConsumer(
    IOptions<RabbitMqOptions> options,
    IInventoryReservationResultProcessor resultProcessor,
    IPaymentAuthorizationResultProcessor paymentResultProcessor,
    ILogger<InventoryReservationResultConsumer> logger) : BackgroundService
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
    private readonly RabbitMqOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        IConnection? connection = null;
        IChannel? channel = null;
        try
        {
            var factory = new ConnectionFactory
            {
                HostName = _options.HostName,
                Port = _options.Port,
                UserName = _options.UserName,
                Password = _options.Password,
                AutomaticRecoveryEnabled = true,
                TopologyRecoveryEnabled = true
            };
            connection = await factory.CreateConnectionAsync(stoppingToken);
            channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
            await DeclareTopologyAsync(channel, stoppingToken);
            await channel.BasicQosAsync(0, 1, false, stoppingToken);

            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += async (_, delivery) =>
            {
                try
                {
                    await ProcessDeliveryAsync(channel, delivery, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    // Closing the channel returns the unacknowledged result for redelivery.
                }
                catch (Exception exception)
                {
                    logger.LogError(exception, "Inventory reservation result delivery {DeliveryTag} could not be acknowledged.", delivery.DeliveryTag);
                }
            };

            await channel.BasicConsumeAsync(
                queue: _options.SagaResultQueueName,
                autoAck: false,
                consumer: consumer,
                cancellationToken: stoppingToken);
            logger.LogInformation("Consuming Inventory reservation results from {QueueName}.", _options.SagaResultQueueName);
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation("Inventory reservation result consumer is stopping.");
        }
        finally
        {
            if (channel is not null)
            {
                try { if (channel.IsOpen) await channel.CloseAsync(CancellationToken.None); }
                catch (Exception exception) { logger.LogWarning(exception, "Failed to close Ordering result-consumer channel cleanly."); }
                await channel.DisposeAsync();
            }
            if (connection is not null)
            {
                try { if (connection.IsOpen) await connection.CloseAsync(CancellationToken.None); }
                catch (Exception exception) { logger.LogWarning(exception, "Failed to close Ordering result-consumer connection cleanly."); }
                await connection.DisposeAsync();
            }
        }
    }

    private async Task ProcessDeliveryAsync(IChannel channel, BasicDeliverEventArgs delivery, CancellationToken cancellationToken)
    {
        try
        {
            SagaResultProcessingOutcome outcome;
            if (string.Equals(delivery.RoutingKey, _options.InventoryReservationSucceededRoutingKey, StringComparison.Ordinal))
            {
                var result = JsonSerializer.Deserialize<InventoryReservationSucceededIntegrationEvent>(delivery.Body.Span, SerializerOptions)
                    ?? throw new JsonException("Inventory reservation success payload was empty.");
                outcome = await resultProcessor.ProcessAsync(result, cancellationToken);
            }
            else if (string.Equals(delivery.RoutingKey, _options.InventoryReservationFailedRoutingKey, StringComparison.Ordinal))
            {
                var result = JsonSerializer.Deserialize<InventoryReservationFailedIntegrationEvent>(delivery.Body.Span, SerializerOptions)
                    ?? throw new JsonException("Inventory reservation failure payload was empty.");
                outcome = await resultProcessor.ProcessAsync(result, cancellationToken);
            }
            else if (string.Equals(delivery.RoutingKey, _options.PaymentAuthorizationSucceededRoutingKey, StringComparison.Ordinal))
            {
                var result = JsonSerializer.Deserialize<PaymentAuthorizationSucceededIntegrationEvent>(delivery.Body.Span, SerializerOptions)
                    ?? throw new JsonException("Payment authorization success payload was empty.");
                outcome = await paymentResultProcessor.ProcessAsync(result, cancellationToken);
            }
            else if (string.Equals(delivery.RoutingKey, _options.PaymentAuthorizationFailedRoutingKey, StringComparison.Ordinal))
            {
                var result = JsonSerializer.Deserialize<PaymentAuthorizationFailedIntegrationEvent>(delivery.Body.Span, SerializerOptions)
                    ?? throw new JsonException("Payment authorization failure payload was empty.");
                outcome = await paymentResultProcessor.ProcessAsync(result, cancellationToken);
            }
            else
            {
                throw new JsonException("Inventory reservation result routing key is unsupported.");
            }

            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken);
            logger.LogInformation("Inventory reservation result {Outcome} acknowledged for delivery {DeliveryTag}.", outcome, delivery.DeliveryTag);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException)
        {
            logger.LogError(exception, "Invalid or mismatched Inventory reservation result on delivery {DeliveryTag}; routing to DLQ.", delivery.DeliveryTag);
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false, cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Inventory reservation result processing failed on delivery {DeliveryTag}; returning for redelivery.", delivery.DeliveryTag);
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true, cancellationToken);
        }
    }

    private async Task DeclareTopologyAsync(IChannel channel, CancellationToken cancellationToken)
    {
        await channel.ExchangeDeclareAsync(
            exchange: _options.ExchangeName,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(
            exchange: _options.SagaResultDeadLetterExchangeName,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(
            queue: _options.SagaResultQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = _options.SagaResultDeadLetterExchangeName,
                ["x-dead-letter-routing-key"] = _options.SagaResultDeadLetterRoutingKey
            },
            cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(
            queue: _options.SagaResultDeadLetterQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: cancellationToken);
        await channel.QueueBindAsync(_options.SagaResultQueueName, _options.ExchangeName,
            _options.InventoryReservationSucceededRoutingKey, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(_options.SagaResultQueueName, _options.ExchangeName,
            _options.InventoryReservationFailedRoutingKey, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(_options.SagaResultQueueName, _options.ExchangeName,
            _options.PaymentAuthorizationSucceededRoutingKey, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(_options.SagaResultQueueName, _options.ExchangeName,
            _options.PaymentAuthorizationFailedRoutingKey, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(_options.SagaResultDeadLetterQueueName, _options.SagaResultDeadLetterExchangeName,
            _options.SagaResultDeadLetterRoutingKey, cancellationToken: cancellationToken);
    }
}
