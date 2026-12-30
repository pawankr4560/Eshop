using System.Text;
using System.Text.Json;
using EShop.Contracts.Events;
using Microsoft.Extensions.Options;
using Payment.Infrastructure.Authorization;
using Payment.Worker.Configuration;

namespace Payment.Worker.Messaging;

public sealed class PaymentRequestMessageHandler(
    IPaymentAuthorizationProcessor processor,
    IOptions<RabbitMqOptions> options,
    ILogger<PaymentRequestMessageHandler> logger)
{
    public const string RetryCountHeaderName = "x-retry-count";
    public const string OriginalRoutingKeyHeaderName = "x-original-routing-key";
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
    private readonly RabbitMqOptions _options = options.Value;

    public async Task HandleAsync(
        string routingKey,
        ReadOnlyMemory<byte> body,
        PaymentRetryMessageProperties originalProperties,
        ulong deliveryTag,
        IPaymentMessageAcknowledger acknowledger,
        IPaymentRetryMessagePublisher retryPublisher,
        IPaymentAuthorizationResultPublisher resultPublisher,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(originalProperties);
        ArgumentNullException.ThrowIfNull(acknowledger);
        ArgumentNullException.ThrowIfNull(retryPublisher);
        ArgumentNullException.ThrowIfNull(resultPublisher);

        var retryCountValid = TryReadRetryCount(originalProperties.Headers, out var retryCount);
        if (routingKey == _options.RetryReturnRoutingKey &&
            originalProperties.Headers.TryGetValue(OriginalRoutingKeyHeaderName, out var originalRoute) &&
            TryReadOriginalRoutingKey(originalRoute, out var restoredRoutingKey))
        {
            routingKey = restoredRoutingKey;
        }
        if (!retryCountValid)
        {
            retryCount = _options.MaxAttempts - 1;
            logger.LogWarning("Invalid retry count on payment delivery {DeliveryTag}; treating it as the final attempt.", deliveryTag);
        }

        var attemptNumber = retryCount + 1;
        Guid? eventId = null;
        Exception? failure = null;
        try
        {
            if (!string.Equals(routingKey, _options.PaymentAuthorizationRequestedRoutingKey, StringComparison.Ordinal))
                throw new JsonException("Payment authorization request routing key is not recognized.");

            var request = JsonSerializer.Deserialize<PaymentAuthorizationRequestedIntegrationEvent>(body.Span, SerializerOptions)
                ?? throw new JsonException("The payment authorization request payload was empty.");
            eventId = request.EventId;
            var result = await processor.ProcessAsync(request, cancellationToken);
            await resultPublisher.PublishAsync(result, cancellationToken);
            await acknowledger.AcknowledgeAsync(deliveryTag, cancellationToken);
            logger.LogInformation(
                "Published payment authorization result {ResultType} for request {EventId} and attempt {PaymentAttemptId}.",
                result.EventType,
                eventId,
                request.PaymentAttemptId);
            return;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            failure = exception;
        }

        if (attemptNumber >= _options.MaxAttempts)
        {
            logger.LogError(failure,
                "Payment authorization request {EventId} failed on attempt {AttemptNumber}; rejecting for DLQ routing.",
                eventId,
                attemptNumber);
            await acknowledger.RejectAsync(deliveryTag, requeue: false, cancellationToken);
            return;
        }

        try
        {
            await retryPublisher.PublishRetryAsync(body, originalProperties, routingKey, retryCount + 1, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception,
                "Retry publication failed for payment authorization request {EventId}; original delivery remains unacknowledged.",
                eventId);
            throw;
        }

        logger.LogWarning(failure,
            "Payment authorization request {EventId} failed on attempt {AttemptNumber}; retry {RetryCount} was publisher-confirmed.",
            eventId,
            attemptNumber,
            retryCount + 1);
        await acknowledger.AcknowledgeAsync(deliveryTag, cancellationToken);
    }

    private static bool TryReadOriginalRoutingKey(object? value, out string routingKey)
    {
        routingKey = value switch
        {
            string text => text,
            byte[] bytes => Encoding.UTF8.GetString(bytes),
            _ => string.Empty
        };
        return !string.IsNullOrWhiteSpace(routingKey);
    }

    private static bool TryReadRetryCount(IReadOnlyDictionary<string, object?> headers, out int retryCount)
    {
        retryCount = 0;
        if (!headers.TryGetValue(RetryCountHeaderName, out var value))
            return true;

        switch (value)
        {
            case byte count:
                retryCount = count;
                return true;
            case short count when count >= 0:
                retryCount = count;
                return true;
            case int count when count >= 0:
                retryCount = count;
                return true;
            case long count when count is >= 0 and <= int.MaxValue:
                retryCount = (int)count;
                return true;
            case string text when int.TryParse(text, out var parsed) && parsed >= 0:
                retryCount = parsed;
                return true;
            case byte[] bytes when int.TryParse(Encoding.UTF8.GetString(bytes), out var parsed) && parsed >= 0:
                retryCount = parsed;
                return true;
            default:
                return false;
        }
    }
}
