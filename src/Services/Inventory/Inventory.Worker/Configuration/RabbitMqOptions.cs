namespace Inventory.Worker.Configuration;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    public string HostName { get; set; } = "localhost";

    public int Port { get; set; } = 5672;

    public string UserName { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string ExchangeName { get; set; } = "order.events";

    public string InventoryQueueName { get; set; } = "inventory.order-created";

    public string SagaCommandQueueName { get; set; } = "inventory.saga-commands";

    public string SagaRetryQueueName { get; set; } = "inventory.saga-commands.retry";

    public string ReservationRequestedRoutingKey { get; set; } = "inventory.reservation.requested";

    public string ReleaseRequestedRoutingKey { get; set; } = "inventory.release.requested";

    public string SagaRetryRoutingKey { get; set; } = "inventory.saga-commands.retry";

    public string SagaRetryReturnRoutingKey { get; set; } = "inventory.saga-commands.retry-return";

    public string OrderCreatedRoutingKey { get; set; } = "order.created";

    public string RetryQueueName { get; set; } = "inventory.order-created.retry";

    public string DeadLetterQueueName { get; set; } = "inventory.order-created.dlq";

    public string RetryExchangeName { get; set; } = "inventory.retry";

    public string RetryRoutingKey { get; set; } = "inventory.order-created.retry";

    public string RetryReturnRoutingKey { get; set; } = "inventory.order-created.retry-return";

    public string DeadLetterExchangeName { get; set; } = "inventory.dlx";

    public string DeadLetterRoutingKey { get; set; } = "inventory.order-created.dlq";

    public int MaxAttempts { get; set; } = 3;

    public int RetryDelayMilliseconds { get; set; } = 10_000;

    public static bool IsValid(RabbitMqOptions options) =>
        !string.IsNullOrWhiteSpace(options.HostName) &&
        options.Port is > 0 and <= 65535 &&
        !string.IsNullOrWhiteSpace(options.UserName) &&
        !string.IsNullOrWhiteSpace(options.Password) &&
        !string.IsNullOrWhiteSpace(options.ExchangeName) &&
        !string.IsNullOrWhiteSpace(options.InventoryQueueName) &&
        !string.IsNullOrWhiteSpace(options.SagaCommandQueueName) &&
        !string.IsNullOrWhiteSpace(options.SagaRetryQueueName) &&
        !string.IsNullOrWhiteSpace(options.ReservationRequestedRoutingKey) &&
        !string.IsNullOrWhiteSpace(options.ReleaseRequestedRoutingKey) &&
        !string.IsNullOrWhiteSpace(options.SagaRetryRoutingKey) &&
        !string.IsNullOrWhiteSpace(options.SagaRetryReturnRoutingKey) &&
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
