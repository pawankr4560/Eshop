using Notification.Worker.Configuration;

namespace Notification.Worker.Messaging;

public sealed record RabbitMqQueueBinding(string QueueName, string ExchangeName, string RoutingKey);

public static class NotificationRabbitMqTopology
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

    public static IReadOnlyList<RabbitMqQueueBinding> CreateBindings(RabbitMqOptions options) =>
    [
        new(options.NotificationQueueName, options.ExchangeName, options.OrderCreatedRoutingKey),
        new(options.RetryQueueName, options.RetryExchangeName, options.RetryRoutingKey),
        new(options.NotificationQueueName, options.RetryExchangeName, options.RetryReturnRoutingKey),
        new(options.DeadLetterQueueName, options.DeadLetterExchangeName, options.DeadLetterRoutingKey)
    ];
}
