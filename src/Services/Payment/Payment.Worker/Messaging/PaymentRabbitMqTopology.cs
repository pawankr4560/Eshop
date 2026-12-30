using Payment.Worker.Configuration;

namespace Payment.Worker.Messaging;

public sealed record RabbitMqQueueBinding(string QueueName, string ExchangeName, string RoutingKey);

public static class PaymentRabbitMqTopology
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
        new(options.QueueName, options.ExchangeName, options.PaymentAuthorizationRequestedRoutingKey),
        new(options.RetryQueueName, options.RetryExchangeName, options.RetryRoutingKey),
        new(options.QueueName, options.RetryExchangeName, options.RetryReturnRoutingKey),
        new(options.DeadLetterQueueName, options.DeadLetterExchangeName, options.DeadLetterRoutingKey)
    ];
}
