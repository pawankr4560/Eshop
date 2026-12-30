using Microsoft.Extensions.Options;
using Payment.Worker.Configuration;
using Payment.Worker.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Payment.Worker;

public sealed class PaymentAuthorizationRequestConsumer(
    IOptions<RabbitMqOptions> options,
    PaymentRequestMessageHandler messageHandler,
    ILogger<PaymentAuthorizationRequestConsumer> logger) : BackgroundService
{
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
            channel = await connection.CreateChannelAsync(
                new CreateChannelOptions(
                    publisherConfirmationsEnabled: true,
                    publisherConfirmationTrackingEnabled: true),
                stoppingToken);

            await DeclareTopologyAsync(channel, stoppingToken);
            await channel.BasicQosAsync(
                prefetchSize: 0,
                prefetchCount: _options.PrefetchCount,
                global: false,
                cancellationToken: stoppingToken);

            var acknowledger = new RabbitMqPaymentMessageAcknowledger(channel);
            var retryPublisher = new RabbitMqPaymentRetryMessagePublisher(channel, _options);
            var resultPublisher = new PaymentAuthorizationResultPublisher(
                new RabbitMqPaymentPublishTransport(channel),
                options);
            var fatalConsumerError = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += async (_, delivery) =>
            {
                try
                {
                    var properties = new PaymentRetryMessageProperties(
                        delivery.BasicProperties.ContentType,
                        delivery.BasicProperties.ContentEncoding,
                        delivery.BasicProperties.CorrelationId,
                        delivery.BasicProperties.MessageId,
                        delivery.BasicProperties.Type,
                        delivery.BasicProperties.AppId,
                        delivery.BasicProperties.ReplyTo,
                        delivery.BasicProperties.Headers?.ToDictionary(
                            header => header.Key,
                            header => (object?)header.Value,
                            StringComparer.Ordinal) ?? new Dictionary<string, object?>(StringComparer.Ordinal));

                    await messageHandler.HandleAsync(
                        delivery.RoutingKey,
                        delivery.Body.ToArray(),
                        properties,
                        delivery.DeliveryTag,
                        acknowledger,
                        retryPublisher,
                        resultPublisher,
                        stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    // Closing the channel returns any unacknowledged request for redelivery.
                }
                catch (Exception exception)
                {
                    logger.LogError(exception,
                        "Payment request retry handling failed; stopping the consumer to redeliver the unacknowledged request.");
                    fatalConsumerError.TrySetResult(exception);
                }
            };

            await channel.BasicConsumeAsync(
                queue: _options.QueueName,
                autoAck: false,
                consumer: consumer,
                cancellationToken: stoppingToken);
            logger.LogInformation(
                "Consuming payment authorization requests from {QueueName} with maximum attempts {MaxAttempts}, retry delay {RetryDelayMilliseconds} ms, and prefetch {PrefetchCount}.",
                _options.QueueName,
                _options.MaxAttempts,
                _options.RetryDelayMilliseconds,
                _options.PrefetchCount);

            var stopping = Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
            if (await Task.WhenAny(stopping, fatalConsumerError.Task) == fatalConsumerError.Task)
            {
                throw new InvalidOperationException(
                    "Payment request retry handling failed; the unacknowledged request will be redelivered when the channel closes.",
                    await fatalConsumerError.Task);
            }
            await stopping;
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation("Payment authorization request consumer is stopping.");
        }
        finally
        {
            if (channel is not null)
            {
                try { if (channel.IsOpen) await channel.CloseAsync(CancellationToken.None); }
                catch (Exception exception) { logger.LogWarning(exception, "Failed to close the Payment RabbitMQ channel cleanly."); }
                try { await channel.DisposeAsync(); }
                catch (Exception exception) { logger.LogWarning(exception, "Failed to dispose the Payment RabbitMQ channel cleanly."); }
            }

            if (connection is not null)
            {
                try { if (connection.IsOpen) await connection.CloseAsync(CancellationToken.None); }
                catch (Exception exception) { logger.LogWarning(exception, "Failed to close the Payment RabbitMQ connection cleanly."); }
                try { await connection.DisposeAsync(); }
                catch (Exception exception) { logger.LogWarning(exception, "Failed to dispose the Payment RabbitMQ connection cleanly."); }
            }
        }
    }

    private async Task DeclareTopologyAsync(IChannel channel, CancellationToken cancellationToken)
    {
        await channel.ExchangeDeclareAsync(
            _options.ExchangeName, ExchangeType.Direct, durable: true, autoDelete: false,
            cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(
            _options.RetryExchangeName, ExchangeType.Direct, durable: true, autoDelete: false,
            cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(
            _options.DeadLetterExchangeName, ExchangeType.Direct, durable: true, autoDelete: false,
            cancellationToken: cancellationToken);

        await channel.QueueDeclareAsync(
            queue: _options.QueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: PaymentRabbitMqTopology.CreateMainQueueArguments(_options),
            cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(
            queue: _options.RetryQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: PaymentRabbitMqTopology.CreateRetryQueueArguments(_options),
            cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(
            queue: _options.DeadLetterQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: cancellationToken);

        foreach (var binding in PaymentRabbitMqTopology.CreateBindings(_options))
        {
            await channel.QueueBindAsync(
                binding.QueueName,
                binding.ExchangeName,
                binding.RoutingKey,
                cancellationToken: cancellationToken);
        }
    }
}
