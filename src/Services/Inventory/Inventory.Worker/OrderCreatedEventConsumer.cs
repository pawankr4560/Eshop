using Inventory.Worker.Configuration;
using Inventory.Worker.Messaging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Inventory.Worker;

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
                    var messageBody = eventArgs.Body.ToArray();
                    var headers = eventArgs.BasicProperties.Headers?.ToDictionary(
                        header => header.Key,
                        header => (object?)header.Value,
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
                        messageBody,
                        properties,
                        eventArgs.DeliveryTag,
                        acknowledger,
                        retryPublisher,
                        stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    // Closing the channel returns the unacknowledged delivery to RabbitMQ.
                }
                catch (Exception exception)
                {
                    logger.LogError(exception, "Retry handling failed. Stopping the consumer so the original delivery can be redelivered.");
                    fatalConsumerError.TrySetResult(exception);
                }
            };

            await channel.BasicConsumeAsync(
                queue: _options.InventoryQueueName,
                autoAck: false,
                consumer: consumer,
                cancellationToken: stoppingToken);

            logger.LogInformation(
                "Consuming order-created events from queue {QueueName} with maximum attempts {MaxAttempts} and retry delay {RetryDelayMilliseconds} ms.",
                _options.InventoryQueueName,
                _options.MaxAttempts,
                _options.RetryDelayMilliseconds);

            var stoppingTask = Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
            var completedTask = await Task.WhenAny(stoppingTask, fatalConsumerError.Task);
            if (completedTask == fatalConsumerError.Task)
            {
                throw new InvalidOperationException("Inventory event retry handling failed. The unacknowledged delivery will be requeued when the channel closes.", await fatalConsumerError.Task);
            }

            await stoppingTask;
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation("Order-created event consumer is stopping.");
        }
        finally
        {
            if (channel is not null)
            {
                try
                {
                    if (channel.IsOpen)
                    {
                        await channel.CloseAsync(CancellationToken.None);
                    }
                }
                catch (Exception exception)
                {
                    logger.LogWarning(exception, "Failed to close the RabbitMQ consumer channel cleanly.");
                }

                try
                {
                    await channel.DisposeAsync();
                }
                catch (Exception exception)
                {
                    logger.LogWarning(exception, "Failed to dispose the RabbitMQ consumer channel cleanly.");
                }
            }

            if (connection is not null)
            {
                try
                {
                    if (connection.IsOpen)
                    {
                        await connection.CloseAsync(CancellationToken.None);
                    }
                }
                catch (Exception exception)
                {
                    logger.LogWarning(exception, "Failed to close the RabbitMQ connection cleanly.");
                }

                try
                {
                    await connection.DisposeAsync();
                }
                catch (Exception exception)
                {
                    logger.LogWarning(exception, "Failed to dispose the RabbitMQ connection cleanly.");
                }
            }
        }
    }

    private async Task DeclareTopologyAsync(IChannel channel, CancellationToken cancellationToken)
    {
        await channel.ExchangeDeclareAsync(
            exchange: _options.ExchangeName,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            arguments: null,
            cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(
            exchange: _options.RetryExchangeName,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            arguments: null,
            cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(
            exchange: _options.DeadLetterExchangeName,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            arguments: null,
            cancellationToken: cancellationToken);

        await channel.QueueDeclareAsync(
            queue: _options.InventoryQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: InventoryRabbitMqTopology.CreateMainQueueArguments(_options),
            cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(
            queue: _options.RetryQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: InventoryRabbitMqTopology.CreateRetryQueueArguments(_options),
            cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(
            queue: _options.DeadLetterQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(
            queue: _options.SagaCommandQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: InventoryRabbitMqTopology.CreateSagaQueueArguments(_options),
            cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(
            queue: _options.SagaRetryQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: InventoryRabbitMqTopology.CreateSagaRetryQueueArguments(_options),
            cancellationToken: cancellationToken);

        foreach (var binding in InventoryRabbitMqTopology.CreateBindings(_options))
        {
            await channel.QueueBindAsync(
                queue: binding.QueueName,
                exchange: binding.ExchangeName,
                routingKey: binding.RoutingKey,
                arguments: null,
                cancellationToken: cancellationToken);
        }
    }
}
