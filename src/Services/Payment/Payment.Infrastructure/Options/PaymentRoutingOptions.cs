namespace Payment.Infrastructure.Options;

public sealed class PaymentRoutingOptions
{
    public const string SectionName = "RabbitMq";

    public string PaymentAuthorizationSucceededRoutingKey { get; set; } = "payment.authorization.succeeded";

    public string PaymentAuthorizationFailedRoutingKey { get; set; } = "payment.authorization.failed";

    public static bool IsValid(PaymentRoutingOptions options) =>
        !string.IsNullOrWhiteSpace(options.PaymentAuthorizationSucceededRoutingKey) &&
        options.PaymentAuthorizationSucceededRoutingKey.Length <= 200 &&
        !string.IsNullOrWhiteSpace(options.PaymentAuthorizationFailedRoutingKey) &&
        options.PaymentAuthorizationFailedRoutingKey.Length <= 200;

    public const string ValidationMessage =
        "Payment authorization result routing keys must be provided and at most 200 characters long.";
}
