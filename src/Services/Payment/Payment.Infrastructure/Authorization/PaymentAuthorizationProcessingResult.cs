namespace Payment.Infrastructure.Authorization;

public sealed record PaymentAuthorizationProcessingResult(
    string EventType,
    string Payload,
    string RoutingKey);
