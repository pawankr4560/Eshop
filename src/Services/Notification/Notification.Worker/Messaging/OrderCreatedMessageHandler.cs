using System.Text.Json;
using EShop.Contracts.Events;
using Microsoft.Extensions.Options;
using Notification.Infrastructure.Idempotency;
using Notification.Worker.Configuration;

namespace Notification.Worker.Messaging;

public sealed class OrderCreatedMessageHandler(
    IOrderCreatedEventProcessor eventProcessor,
    IIdempotentEventExecutor idempotentEventExecutor,
    IOptions<RabbitMqOptions> options,
    ILogger<OrderCreatedMessageHandler> logger)
{
    public const string RetryCountHeaderName = "x-retry-count";

    private static readonly JsonSerializerOptions SerializerOptions = CreateSerializerOptions();
    private readonly RabbitMqOptions _options = options.Value;

    private static JsonSerializerOptions CreateSerializerOptions()
    {
        var serializerOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        serializerOptions.Converters.Add(new OrderCreatedIntegrationEventJsonConverter());
        return serializerOptions;
    }

    public async Task HandleAsync(
        ReadOnlyMemory<byte> body,
        RetryMessageProperties originalProperties,
        ulong deliveryTag,
        IMessageAcknowledger acknowledger,
        IRetryMessagePublisher retryPublisher,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(originalProperties);
        ArgumentNullException.ThrowIfNull(acknowledger);
        ArgumentNullException.ThrowIfNull(retryPublisher);

        var headerIsValid = TryReadRetryCount(originalProperties.Headers, out var currentRetryCount);
        if (!headerIsValid)
        {
            currentRetryCount = Math.Max(0, _options.MaxAttempts - 1);
            logger.LogWarning(
                "Invalid retry count header on notification delivery {DeliveryTag}. Treating it as the final attempt {AttemptNumber}.",
                deliveryTag,
                _options.MaxAttempts);
        }

        var attemptNumber = currentRetryCount + 1;
        OrderCreatedIntegrationEvent integrationEvent;
        try
        {
            integrationEvent = JsonSerializer.Deserialize<OrderCreatedIntegrationEvent>(body.Span, SerializerOptions)
                ?? throw new JsonException("The order-created event payload was empty.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Failed to deserialize order-created notification delivery {DeliveryTag}.", deliveryTag);
            await acknowledger.RejectAsync(deliveryTag, requeue: false, cancellationToken);
            return;
        }

        Exception? processingFailure = null;
        EventExecutionResult? executionResult = null;
        try
        {
            executionResult = await idempotentEventExecutor.ExecuteOnceAsync(
                integrationEvent.EventId,
                token => eventProcessor.ProcessAsync(integrationEvent, attemptNumber, token),
                cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            processingFailure = exception;
        }

        if (processingFailure is null)
        {
            if (executionResult == EventExecutionResult.AlreadyProcessed)
            {
                logger.LogInformation(
                    "Duplicate notification event {EventId} for order {OrderId} was already processed. Acknowledging without repeating processing.",
                    integrationEvent.EventId,
                    integrationEvent.OrderId);
            }

            await acknowledger.AcknowledgeAsync(deliveryTag, cancellationToken);
            return;
        }

        {
            if (attemptNumber >= _options.MaxAttempts)
            {
                logger.LogError(
                    processingFailure,
                    "Notification event {EventId} for order {OrderId} failed on attempt {AttemptNumber}. Rejecting for DLQ routing.",
                    integrationEvent.EventId,
                    integrationEvent.OrderId,
                    attemptNumber);
                await acknowledger.RejectAsync(deliveryTag, requeue: false, cancellationToken);
                return;
            }

            var nextRetryCount = currentRetryCount + 1;
            try
            {
                await retryPublisher.PublishRetryAsync(body, originalProperties, nextRetryCount, cancellationToken);
            }
            catch (Exception publishException) when (publishException is not OperationCanceledException)
            {
                logger.LogError(
                    publishException,
                    "Retry publish failed for notification event {EventId} and order {OrderId} on attempt {AttemptNumber}. The original delivery remains unacknowledged.",
                    integrationEvent.EventId,
                    integrationEvent.OrderId,
                    attemptNumber);
                throw;
            }

            logger.LogWarning(
                processingFailure,
                "Notification event {EventId} for order {OrderId} failed on attempt {AttemptNumber}. Retry {RetryCount} was confirmed by RabbitMQ.",
                integrationEvent.EventId,
                integrationEvent.OrderId,
                attemptNumber,
                nextRetryCount);
            await acknowledger.AcknowledgeAsync(deliveryTag, cancellationToken);
        }
    }

    private static bool TryReadRetryCount(IReadOnlyDictionary<string, object?> headers, out int retryCount)
    {
        retryCount = 0;
        if (!headers.TryGetValue(RetryCountHeaderName, out var value))
        {
            return true;
        }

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
            case byte[] bytes when int.TryParse(System.Text.Encoding.UTF8.GetString(bytes), out var parsed) && parsed >= 0:
                retryCount = parsed;
                return true;
            default:
                return false;
        }
    }
}
