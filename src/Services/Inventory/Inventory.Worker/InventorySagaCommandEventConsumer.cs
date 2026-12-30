using Inventory.Worker.Configuration;
using Inventory.Worker.Messaging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Inventory.Worker;

public sealed class InventorySagaCommandEventConsumer(
    IOptions<RabbitMqOptions> options,
    InventorySagaCommandMessageHandler messageHandler,
    ILogger<InventorySagaCommandEventConsumer> logger) : BackgroundService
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
                new CreateChannelOptions(true, true), stoppingToken);
            await DeclareTopologyAsync(channel, stoppingToken);
            await channel.BasicQosAsync(0, 1, false, stoppingToken);

            var acknowledger = new RabbitMqMessageAcknowledger(channel);
            var retryPublisher = new RabbitMqInventorySagaRetryPublisher(channel, _options);
            var resultPublisher = new RabbitMqInventorySagaResultPublisher(
                new RabbitMqInventoryPublishTransport(channel), _options);
            var fatalError = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += async (_, args) =>
            {
                try
                {
                    var properties = new RetryMessageProperties(
                        args.BasicProperties.ContentType,
                        args.BasicProperties.ContentEncoding,
                        args.BasicProperties.CorrelationId,
                        args.BasicProperties.MessageId,
                        args.BasicProperties.Type,
                        args.BasicProperties.AppId,
                        args.BasicProperties.ReplyTo,
                        args.BasicProperties.Headers?.ToDictionary(
                            pair => pair.Key,
                            pair => (object?)pair.Value,
                            StringComparer.Ordinal) ?? new Dictionary<string, object?>(StringComparer.Ordinal));

                    await messageHandler.HandleAsync(
                        args.RoutingKey,
                        args.Body.ToArray(),
                        properties,
                        args.DeliveryTag,
                        acknowledger,
                        retryPublisher,
                        resultPublisher,
                        stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    // Closing the channel returns any unacknowledged command for redelivery.
                }
                catch (Exception exception)
                {
                    logger.LogError(exception, "Inventory Saga command handling failed; stopping to redeliver the unacknowledged command.");
                    fatalError.TrySetResult(exception);
                }
            };

            await channel.BasicConsumeAsync(_options.SagaCommandQueueName, autoAck: false, consumer, stoppingToken);
            logger.LogInformation("Consuming Inventory Saga commands from {QueueName}.", _options.SagaCommandQueueName);
            var stopping = Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
            if (await Task.WhenAny(stopping, fatalError.Task) == fatalError.Task)
            {
                throw new InvalidOperationException("Inventory Saga command handling failed; unacknowledged delivery will be redelivered.", await fatalError.Task);
            }
            await stopping;
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation("Inventory Saga command consumer is stopping.");
        }
        finally
        {
            if (channel is not null)
            {
                try { if (channel.IsOpen) await channel.CloseAsync(CancellationToken.None); }
                catch (Exception exception) { logger.LogWarning(exception, "Failed to close Inventory Saga RabbitMQ channel cleanly."); }
                await channel.DisposeAsync();
            }
            if (connection is not null)
            {
                try { if (connection.IsOpen) await connection.CloseAsync(CancellationToken.None); }
                catch (Exception exception) { logger.LogWarning(exception, "Failed to close Inventory Saga RabbitMQ connection cleanly."); }
                await connection.DisposeAsync();
            }
        }
    }

    private async Task DeclareTopologyAsync(IChannel channel, CancellationToken cancellationToken)
    {
        await channel.ExchangeDeclareAsync(_options.ExchangeName, ExchangeType.Direct, true, false, cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(_options.RetryExchangeName, ExchangeType.Direct, true, false, cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(_options.DeadLetterExchangeName, ExchangeType.Direct, true, false, cancellationToken: cancellationToken);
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
        await channel.QueueDeclareAsync(
            queue: _options.DeadLetterQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: cancellationToken);
        foreach (var binding in InventoryRabbitMqTopology.CreateBindings(_options).Where(binding =>
                     binding.QueueName is var queue && (queue == _options.SagaCommandQueueName || queue == _options.SagaRetryQueueName || queue == _options.DeadLetterQueueName)))
        {
            await channel.QueueBindAsync(binding.QueueName, binding.ExchangeName, binding.RoutingKey, cancellationToken: cancellationToken);
        }
    }
}
