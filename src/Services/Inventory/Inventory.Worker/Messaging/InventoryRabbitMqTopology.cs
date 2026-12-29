using Inventory.Worker.Configuration;

namespace Inventory.Worker.Messaging;

public sealed record RabbitMqQueueBinding(string QueueName, string ExchangeName, string RoutingKey);

public static class InventoryRabbitMqTopology
{
    public static IDictionary<string, object?> CreateMainQueueArguments(RabbitMqOptions options) =>
        new Dictionary<string, object?>
        {
            ["x-dead-letter-exchange"] = options.DeadLetterExchangeName,
            ["x-dead-letter-routing-key"] = options.DeadLetterRoutingKey
        };

    public static IDictionary<string, object?> CreateRetryQueueArguments(RabbitMqOptions options) =>
        new Dictionary<string, object?>
        {
            ["x-message-ttl"] = (long)options.RetryDelayMilliseconds,
            ["x-dead-letter-exchange"] = options.RetryExchangeName,
            ["x-dead-letter-routing-key"] = options.RetryReturnRoutingKey
        };

    public static IDictionary<string, object?> CreateSagaQueueArguments(RabbitMqOptions options) =>
        new Dictionary<string, object?>
        {
            ["x-dead-letter-exchange"] = options.DeadLetterExchangeName,
            ["x-dead-letter-routing-key"] = options.DeadLetterRoutingKey
        };

    public static IDictionary<string, object?> CreateSagaRetryQueueArguments(RabbitMqOptions options) =>
        new Dictionary<string, object?>
        {
            ["x-message-ttl"] = (long)options.RetryDelayMilliseconds,
            ["x-dead-letter-exchange"] = options.RetryExchangeName,
            ["x-dead-letter-routing-key"] = options.SagaRetryReturnRoutingKey
        };

    public static IReadOnlyList<RabbitMqQueueBinding> CreateBindings(RabbitMqOptions options) =>
    [
        new(options.InventoryQueueName, options.ExchangeName, options.OrderCreatedRoutingKey),
        new(options.RetryQueueName, options.RetryExchangeName, options.RetryRoutingKey),
        new(options.InventoryQueueName, options.RetryExchangeName, options.RetryReturnRoutingKey),
        new(options.DeadLetterQueueName, options.DeadLetterExchangeName, options.DeadLetterRoutingKey),
        new(options.SagaCommandQueueName, options.ExchangeName, options.ReservationRequestedRoutingKey),
        new(options.SagaCommandQueueName, options.ExchangeName, options.ReleaseRequestedRoutingKey),
        new(options.SagaRetryQueueName, options.RetryExchangeName, options.SagaRetryRoutingKey),
        new(options.SagaCommandQueueName, options.RetryExchangeName, options.SagaRetryReturnRoutingKey)
    ];
}
