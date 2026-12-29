namespace Payment.Worker.Configuration;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    public string HostName { get; set; } = "localhost";

    public int Port { get; set; } = 5672;

    public string UserName { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string ExchangeName { get; set; } = "order.events";

    public string QueueName { get; set; } = "payment.authorization-requests";

    public string PaymentAuthorizationRequestedRoutingKey { get; set; } = "payment.authorization.requested";

    public string PaymentAuthorizationSucceededRoutingKey { get; set; } = "payment.authorization.succeeded";

    public string PaymentAuthorizationFailedRoutingKey { get; set; } = "payment.authorization.failed";

    public string RetryQueueName { get; set; } = "payment.authorization-requests.retry";

    public string DeadLetterQueueName { get; set; } = "payment.authorization-requests.dlq";

    public string RetryExchangeName { get; set; } = "payment.retry";

    public string RetryRoutingKey { get; set; } = "payment.authorization-requests.retry";

    public string RetryReturnRoutingKey { get; set; } = "payment.authorization-requests.retry-return";

    public string DeadLetterExchangeName { get; set; } = "payment.dlx";

    public string DeadLetterRoutingKey { get; set; } = "payment.authorization-requests.dlq";

    public int MaxAttempts { get; set; } = 3;

    public int RetryDelayMilliseconds { get; set; } = 10_000;

    public ushort PrefetchCount { get; set; } = 1;

    public static bool IsValid(RabbitMqOptions options) =>
        !string.IsNullOrWhiteSpace(options.HostName) &&
        options.Port is > 0 and <= 65535 &&
        !string.IsNullOrWhiteSpace(options.UserName) &&
        !string.IsNullOrWhiteSpace(options.Password) &&
        !string.IsNullOrWhiteSpace(options.ExchangeName) &&
        !string.IsNullOrWhiteSpace(options.QueueName) &&
        !string.IsNullOrWhiteSpace(options.PaymentAuthorizationRequestedRoutingKey) &&
        !string.IsNullOrWhiteSpace(options.PaymentAuthorizationSucceededRoutingKey) &&
        !string.IsNullOrWhiteSpace(options.PaymentAuthorizationFailedRoutingKey) &&
        !string.IsNullOrWhiteSpace(options.RetryQueueName) &&
        !string.IsNullOrWhiteSpace(options.DeadLetterQueueName) &&
        !string.IsNullOrWhiteSpace(options.RetryExchangeName) &&
        !string.IsNullOrWhiteSpace(options.RetryRoutingKey) &&
        !string.IsNullOrWhiteSpace(options.RetryReturnRoutingKey) &&
        !string.IsNullOrWhiteSpace(options.DeadLetterExchangeName) &&
        !string.IsNullOrWhiteSpace(options.DeadLetterRoutingKey) &&
        options.MaxAttempts > 0 &&
        options.RetryDelayMilliseconds > 0 &&
        options.PrefetchCount > 0;

    public const string ValidationMessage =
        "RabbitMq configuration must provide valid connection settings, payment queue/exchange names, routing keys, retry settings, and prefetch count.";
}
