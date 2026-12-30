namespace Ordering.Infrastructure.Options;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    public string HostName { get; set; } = string.Empty;

    public int Port { get; set; } = 5672;

    public string UserName { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string ExchangeName { get; set; } = "order.events";

    public string OrderCreatedRoutingKey { get; set; } = "order.created";

    public string InventoryReservationRequestedRoutingKey { get; set; } = "inventory.reservation.requested";

    public string InventoryReleaseRequestedRoutingKey { get; set; } = "inventory.release.requested";

    public string PaymentAuthorizationRequestedRoutingKey { get; set; } = "payment.authorization.requested";

    public string SagaResultQueueName { get; set; } = "ordering.inventory-reservation-results";

    public string SagaResultDeadLetterExchangeName { get; set; } = "ordering.dlx";

    public string SagaResultDeadLetterQueueName { get; set; } = "ordering.inventory-reservation-results.dlq";

    public string SagaResultDeadLetterRoutingKey { get; set; } = "ordering.inventory-reservation-results.dlq";

    public string InventoryReservationSucceededRoutingKey { get; set; } = "inventory.reservation.succeeded";

    public string InventoryReservationFailedRoutingKey { get; set; } = "inventory.reservation.failed";

    public string PaymentAuthorizationSucceededRoutingKey { get; set; } = "payment.authorization.succeeded";

    public string PaymentAuthorizationFailedRoutingKey { get; set; } = "payment.authorization.failed";

    public static bool IsValid(RabbitMqOptions options) =>
        !string.IsNullOrWhiteSpace(options.HostName) &&
        options.Port is > 0 and <= 65535 &&
        !string.IsNullOrWhiteSpace(options.UserName) &&
        !string.IsNullOrWhiteSpace(options.Password) &&
        !string.IsNullOrWhiteSpace(options.ExchangeName) &&
        !string.IsNullOrWhiteSpace(options.OrderCreatedRoutingKey) &&
        !string.IsNullOrWhiteSpace(options.InventoryReservationRequestedRoutingKey) &&
        !string.IsNullOrWhiteSpace(options.InventoryReleaseRequestedRoutingKey) &&
        !string.IsNullOrWhiteSpace(options.PaymentAuthorizationRequestedRoutingKey) &&
        !string.IsNullOrWhiteSpace(options.SagaResultQueueName) &&
        !string.IsNullOrWhiteSpace(options.SagaResultDeadLetterExchangeName) &&
        !string.IsNullOrWhiteSpace(options.SagaResultDeadLetterQueueName) &&
        !string.IsNullOrWhiteSpace(options.SagaResultDeadLetterRoutingKey) &&
        !string.IsNullOrWhiteSpace(options.InventoryReservationSucceededRoutingKey) &&
        !string.IsNullOrWhiteSpace(options.InventoryReservationFailedRoutingKey) &&
        !string.IsNullOrWhiteSpace(options.PaymentAuthorizationSucceededRoutingKey) &&
        !string.IsNullOrWhiteSpace(options.PaymentAuthorizationFailedRoutingKey);

    public const string ValidationMessage =
        "RabbitMq configuration must provide connection settings and Saga result queue and routing names.";
}
