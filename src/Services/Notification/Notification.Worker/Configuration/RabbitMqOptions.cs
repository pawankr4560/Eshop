namespace Notification.Worker.Configuration;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    public string HostName { get; set; } = "localhost";

    public int Port { get; set; } = 5672;

    public string UserName { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string ExchangeName { get; set; } = "order.events";

    public string NotificationQueueName { get; set; } = "notification.order-created";

    public string OrderCreatedRoutingKey { get; set; } = "order.created";

    public string RetryQueueName { get; set; } = "notification.order-created.retry";

    public string DeadLetterQueueName { get; set; } = "notification.order-created.dlq";

    public string RetryExchangeName { get; set; } = "notification.retry";

    public string RetryRoutingKey { get; set; } = "notification.order-created.retry";

    public string RetryReturnRoutingKey { get; set; } = "notification.order-created.retry-return";

    public string DeadLetterExchangeName { get; set; } = "notification.dlx";

    public string DeadLetterRoutingKey { get; set; } = "notification.order-created.dlq";

    public int MaxAttempts { get; set; } = 3;

    public int RetryDelayMilliseconds { get; set; } = 10_000;

    public static bool IsValid(RabbitMqOptions options) =>
        !string.IsNullOrWhiteSpace(options.HostName) &&
        options.Port is > 0 and <= 65535 &&
        !string.IsNullOrWhiteSpace(options.UserName) &&
        !string.IsNullOrWhiteSpace(options.Password) &&
        !string.IsNullOrWhiteSpace(options.ExchangeName) &&
        !string.IsNullOrWhiteSpace(options.NotificationQueueName) &&
        !string.IsNullOrWhiteSpace(options.OrderCreatedRoutingKey) &&
        !string.IsNullOrWhiteSpace(options.RetryQueueName) &&
        !string.IsNullOrWhiteSpace(options.DeadLetterQueueName) &&
        !string.IsNullOrWhiteSpace(options.RetryExchangeName) &&
        !string.IsNullOrWhiteSpace(options.RetryRoutingKey) &&
        !string.IsNullOrWhiteSpace(options.RetryReturnRoutingKey) &&
        !string.IsNullOrWhiteSpace(options.DeadLetterExchangeName) &&
        !string.IsNullOrWhiteSpace(options.DeadLetterRoutingKey) &&
        options.MaxAttempts > 0 &&
        options.RetryDelayMilliseconds > 0;

    public const string ValidationMessage =
        "RabbitMq configuration must provide valid connection settings, queue and exchange names, routing keys, MaxAttempts, and RetryDelayMilliseconds.";
}
