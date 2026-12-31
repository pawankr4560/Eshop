using System.Text.Json;
using EShop.Contracts.Events;
using Inventory.Infrastructure.Saga;
using Inventory.Worker.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Inventory.Worker.Messaging;

public sealed class InventorySagaCommandMessageHandler(
    IInventorySagaCommandProcessor processor,
    IOptions<RabbitMqOptions> options,
    IOptions<InventoryOptions> inventoryOptions,
    IHostEnvironment environment,
    ILogger<InventorySagaCommandMessageHandler> logger)
{
    public const string RetryCountHeaderName = "x-retry-count";
    public const string OriginalRoutingKeyHeaderName = "x-original-routing-key";
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
    private readonly RabbitMqOptions _options = options.Value;
    private readonly InventoryOptions _inventoryOptions = inventoryOptions.Value;

    public async Task HandleAsync(
        string routingKey,
        ReadOnlyMemory<byte> body,
        RetryMessageProperties originalProperties,
        ulong deliveryTag,
        IMessageAcknowledger acknowledger,
        IInventorySagaRetryPublisher retryPublisher,
        IInventorySagaResultPublisher resultPublisher,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(acknowledger);
        ArgumentNullException.ThrowIfNull(retryPublisher);
        ArgumentNullException.ThrowIfNull(resultPublisher);
        var retryCountValid = OrderCreatedMessageHandler.TryReadRetryCountForSaga(originalProperties.Headers, out var retryCount);
        if (routingKey == _options.SagaRetryReturnRoutingKey &&
            originalProperties.Headers.TryGetValue(OriginalRoutingKeyHeaderName, out var originalRoute) &&
            TryReadOriginalRoutingKey(originalRoute, out var commandRoutingKey))
        {
            routingKey = commandRoutingKey;
        }
        if (!retryCountValid)
        {
            retryCount = _options.MaxAttempts - 1;
            logger.LogWarning("Invalid retry count on Inventory Saga delivery {DeliveryTag}; treating it as final attempt.", deliveryTag);
        }

        var attemptNumber = retryCount + 1;
        Guid? eventId = null;
        Guid? orderId = null;
        Exception? failure = null;
        try
        {
            InventorySagaCommandResult result;
            if (string.Equals(routingKey, _options.ReservationRequestedRoutingKey, StringComparison.Ordinal))
            {
                var command = JsonSerializer.Deserialize<InventoryReservationRequestedIntegrationEvent>(body.Span, SerializerOptions)
                    ?? throw new JsonException("The inventory reservation command payload was empty.");
                eventId = command.EventId;
                orderId = command.OrderId;
                if (string.Equals(environment.EnvironmentName, "MessagingTest", StringComparison.Ordinal) &&
                    Guid.TryParse(_inventoryOptions.SimulateReservationFailureForOrderId, out var configuredOrderId) &&
                    configuredOrderId == command.OrderId)
                {
                    throw new SimulatedInventoryReservationFailureException();
                }

                result = await processor.ReserveAsync(command, cancellationToken);
            }
            else if (string.Equals(routingKey, _options.ReleaseRequestedRoutingKey, StringComparison.Ordinal))
            {
                var command = JsonSerializer.Deserialize<InventoryReleaseRequestedIntegrationEvent>(body.Span, SerializerOptions)
                    ?? throw new JsonException("The inventory release command payload was empty.");
                eventId = command.EventId;
                orderId = command.OrderId;
                result = await processor.ReleaseAsync(command, cancellationToken);
            }
            else
            {
                throw new JsonException("The Inventory Saga command routing key is not recognized.");
            }

            // Database receipt and business changes are committed by the processor before publishing.
            await resultPublisher.PublishAsync(result, cancellationToken);
            logger.LogInformation(
                "Published Inventory Saga result {ResultType} for command {EventId} and order {OrderId}.",
                result.EventType,
                eventId,
                orderId);
            await acknowledger.AcknowledgeAsync(deliveryTag, cancellationToken);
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
                "Inventory Saga command {EventId} for order {OrderId} failed on attempt {AttemptNumber}; rejecting for DLQ routing.",
                eventId, orderId, attemptNumber);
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
                "Retry publication failed for Inventory Saga command {EventId}; original delivery remains unacknowledged.", eventId);
            throw;
        }

        logger.LogWarning(failure,
            "Inventory Saga command {EventId} for order {OrderId} failed on attempt {AttemptNumber}; retry {RetryCount} was publisher-confirmed.",
            eventId, orderId, attemptNumber, retryCount + 1);
        await acknowledger.AcknowledgeAsync(deliveryTag, cancellationToken);
    }

    private static bool TryReadOriginalRoutingKey(object? value, out string routingKey)
    {
        routingKey = value switch
        {
            string text => text,
            byte[] bytes => System.Text.Encoding.UTF8.GetString(bytes),
            _ => string.Empty
        };
        return !string.IsNullOrWhiteSpace(routingKey);
    }
}

public sealed class SimulatedInventoryReservationFailureException()
    : Exception("Messaging-test inventory reservation failure was simulated for the configured order.");
