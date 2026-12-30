using Microsoft.Extensions.Options;
using Notification.Worker.Configuration;
using Notification.Worker.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Notification.Worker;

public sealed class OrderCreatedEventConsumer(
    IOptions<RabbitMqOptions> options,
    OrderCreatedMessageHandler messageHandler,
    ILogger<OrderCreatedEventConsumer> logger) : BackgroundService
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
            await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancellationToken: stoppingToken);

            var acknowledger = new RabbitMqMessageAcknowledger(channel);
            var retryPublisher = new RabbitMqRetryMessagePublisher(channel, _options);
            var fatalConsumerError = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += async (_, eventArgs) =>
            {
                try
                {
                    var headers = eventArgs.BasicProperties.Headers?.ToDictionary(
                        pair => pair.Key,
                        pair => (object?)pair.Value,
                        StringComparer.Ordinal) ?? new Dictionary<string, object?>(StringComparer.Ordinal);
                    var properties = new RetryMessageProperties(
                        eventArgs.BasicProperties.ContentType,
                        eventArgs.BasicProperties.ContentEncoding,
                        eventArgs.BasicProperties.CorrelationId,
                        eventArgs.BasicProperties.MessageId,
                        eventArgs.BasicProperties.Type,
                        eventArgs.BasicProperties.AppId,
                        eventArgs.BasicProperties.ReplyTo,
                        headers);

                    await messageHandler.HandleAsync(
                        eventArgs.Body.ToArray(),
                        properties,
                        eventArgs.DeliveryTag,
                        acknowledger,
                        retryPublisher,
                        stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    // The channel close returns any unacknowledged delivery to RabbitMQ.
                }
                catch (Exception exception)
                {
                    logger.LogError(exception, "Notification retry handling failed. Stopping the consumer so the original delivery can be redelivered.");
                    fatalConsumerError.TrySetResult(exception);
                }
            };

            await channel.BasicConsumeAsync(
                queue: _options.NotificationQueueName,
                autoAck: false,
                consumer: consumer,
                cancellationToken: stoppingToken);

            logger.LogInformation(
                "Consuming order-created events from queue {QueueName} with maximum attempts {MaxAttempts} and retry delay {RetryDelayMilliseconds} ms.",
                _options.NotificationQueueName,
                _options.MaxAttempts,
                _options.RetryDelayMilliseconds);

            var stoppingTask = Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
            var completedTask = await Task.WhenAny(stoppingTask, fatalConsumerError.Task);
            if (completedTask == fatalConsumerError.Task)
            {
                throw new InvalidOperationException(
                    "Notification retry handling failed. The unacknowledged delivery will be requeued when the channel closes.",
                    await fatalConsumerError.Task);
            }

            await stoppingTask;
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation("Order-created notification consumer is stopping.");
        }
        finally
        {
            if (channel is not null)
            {
                try
                {
                    if (channel.IsOpen) await channel.CloseAsync(CancellationToken.None);
                }
                catch (Exception exception)
                {
                    logger.LogWarning(exception, "Failed to close the RabbitMQ notification channel cleanly.");
                }

                try { await channel.DisposeAsync(); }
                catch (Exception exception) { logger.LogWarning(exception, "Failed to dispose the RabbitMQ notification channel cleanly."); }
            }

            if (connection is not null)
            {
                try
                {
                    if (connection.IsOpen) await connection.CloseAsync(CancellationToken.None);
                }
                catch (Exception exception)
                {
                    logger.LogWarning(exception, "Failed to close the RabbitMQ notification connection cleanly.");
                }

                try { await connection.DisposeAsync(); }
                catch (Exception exception) { logger.LogWarning(exception, "Failed to dispose the RabbitMQ notification connection cleanly."); }
            }
        }
    }

    private async Task DeclareTopologyAsync(IChannel channel, CancellationToken cancellationToken)
    {
        await channel.ExchangeDeclareAsync(_options.ExchangeName, ExchangeType.Direct, durable: true, autoDelete: false, arguments: null, cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(_options.RetryExchangeName, ExchangeType.Direct, durable: true, autoDelete: false, arguments: null, cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(_options.DeadLetterExchangeName, ExchangeType.Direct, durable: true, autoDelete: false, arguments: null, cancellationToken: cancellationToken);

        await channel.QueueDeclareAsync(
            _options.NotificationQueueName, durable: true, exclusive: false, autoDelete: false,
            NotificationRabbitMqTopology.CreateMainQueueArguments(_options), cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(
            _options.RetryQueueName, durable: true, exclusive: false, autoDelete: false,
            NotificationRabbitMqTopology.CreateRetryQueueArguments(_options), cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(
            _options.DeadLetterQueueName, durable: true, exclusive: false, autoDelete: false,
            arguments: null, cancellationToken: cancellationToken);

        foreach (var binding in NotificationRabbitMqTopology.CreateBindings(_options))
        {
            await channel.QueueBindAsync(binding.QueueName, binding.ExchangeName, binding.RoutingKey, arguments: null, cancellationToken: cancellationToken);
        }
    }
}
