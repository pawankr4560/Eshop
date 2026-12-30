using System.Text.Json;
using EShop.Contracts.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Ordering.Application.Interfaces;
using Ordering.Infrastructure.Data;
using Ordering.Infrastructure.Data.Entities;
using Ordering.Infrastructure.Options;

namespace Ordering.Infrastructure.Messaging;

public sealed class OutboxMessageProcessor(
    IDbContextFactory<OrderingDbContext> contextFactory,
    IIntegrationEventPublisher eventPublisher,
    IOptions<OutboxPublisherOptions> options,
    ILogger<OutboxMessageProcessor> logger)
{
    private static readonly JsonSerializerOptions SerializerOptions = CreateSerializerOptions();
    private readonly OutboxPublisherOptions _options = options.Value;

    private static JsonSerializerOptions CreateSerializerOptions()
    {
        var serializerOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        serializerOptions.Converters.Add(new OrderCreatedIntegrationEventJsonConverter());
        return serializerOptions;
    }

    public async Task<int> ProcessPendingBatchAsync(CancellationToken cancellationToken)
    {
        await using var queryContext = await contextFactory.CreateDbContextAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var messageIds = await queryContext.OutboxMessages
            .AsNoTracking()
            .Where(message => message.ProcessedAtUtc == null &&
                              (message.NextAttemptAtUtc == null || message.NextAttemptAtUtc <= now) &&
                              (message.ClaimExpiresAtUtc == null || message.ClaimExpiresAtUtc <= now))
            .OrderBy(message => message.OccurredAtUtc)
            .ThenBy(message => message.Id)
            .Select(message => message.Id)
            .Take(_options.BatchSize)
            .ToListAsync(cancellationToken);

        var claimedCount = 0;
        foreach (var messageId in messageIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (await TryProcessMessageAsync(messageId, cancellationToken))
                {
                    claimedCount++;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Outbox message {OutboxMessageId} failed outside its retry update. The message remains eligible after its claim expires.", messageId);
            }
        }

        return claimedCount;
    }

    private async Task<bool> TryProcessMessageAsync(Guid messageId, CancellationToken cancellationToken)
    {
        await using var dbContext = await contextFactory.CreateDbContextAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var claimToken = Guid.NewGuid();
        var claimExpiresAtUtc = now.AddSeconds(_options.ClaimLeaseSeconds);

        var claimed = await dbContext.OutboxMessages
            .Where(message => message.Id == messageId &&
                              message.ProcessedAtUtc == null &&
                              (message.NextAttemptAtUtc == null || message.NextAttemptAtUtc <= now) &&
                              (message.ClaimExpiresAtUtc == null || message.ClaimExpiresAtUtc <= now))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(message => message.ClaimToken, claimToken)
                .SetProperty(message => message.ClaimExpiresAtUtc, claimExpiresAtUtc), cancellationToken);

        if (claimed == 0)
        {
            return false;
        }

        var outboxMessage = await dbContext.OutboxMessages
            .SingleAsync(message => message.Id == messageId && message.ClaimToken == claimToken, cancellationToken);

        Guid eventId;
        try
        {
            eventId = await PublishStoredEventWithClaimRenewalAsync(outboxMessage, messageId, claimToken, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            outboxMessage.RecordFailure(exception.Message, DateTime.UtcNow.Add(GetRetryDelay(outboxMessage.RetryCount + 1)));
            await dbContext.SaveChangesAsync(cancellationToken);
            logger.LogError(
                exception,
                "Outbox message {OutboxMessageId} for event {EventId} failed on retry count {RetryCount}; next attempt is scheduled at {NextAttemptAtUtc}.",
                outboxMessage.Id,
                TryGetEventId(outboxMessage.Payload),
                outboxMessage.RetryCount,
                outboxMessage.NextAttemptAtUtc);
            return true;
        }

        outboxMessage.MarkProcessed(DateTime.UtcNow);
        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Published outbox message {OutboxMessageId} for event {EventId} after {RetryCount} retries.",
            outboxMessage.Id,
            eventId,
            outboxMessage.RetryCount);
        return true;
    }

    private async Task<Guid> PublishStoredEventWithClaimRenewalAsync(
        OutboxMessage outboxMessage,
        Guid messageId,
        Guid claimToken,
        CancellationToken cancellationToken)
    {
        Guid eventId;
        Func<CancellationToken, Task> publish;
        if (string.Equals(outboxMessage.EventType, typeof(OrderCreatedIntegrationEvent).FullName, StringComparison.Ordinal))
        {
            var integrationEvent = JsonSerializer.Deserialize<OrderCreatedIntegrationEvent>(outboxMessage.Payload, SerializerOptions)
                ?? throw new JsonException("The order-created outbox payload was empty.");
            eventId = integrationEvent.EventId;
            publish = token => eventPublisher.PublishAsync(integrationEvent, token);
        }
        else if (string.Equals(outboxMessage.EventType, typeof(InventoryReservationRequestedIntegrationEvent).FullName, StringComparison.Ordinal))
        {
            var integrationEvent = JsonSerializer.Deserialize<InventoryReservationRequestedIntegrationEvent>(outboxMessage.Payload, SerializerOptions)
                ?? throw new JsonException("The inventory-reservation outbox payload was empty.");
            eventId = integrationEvent.EventId;
            publish = token => eventPublisher.PublishAsync(integrationEvent, token);
        }
        else if (string.Equals(outboxMessage.EventType, typeof(PaymentAuthorizationRequestedIntegrationEvent).FullName, StringComparison.Ordinal))
        {
            var integrationEvent = JsonSerializer.Deserialize<PaymentAuthorizationRequestedIntegrationEvent>(outboxMessage.Payload, SerializerOptions)
                ?? throw new JsonException("The payment-authorization outbox payload was empty.");
            eventId = integrationEvent.EventId;
            publish = token => eventPublisher.PublishAsync(integrationEvent, token);
        }
        else if (string.Equals(outboxMessage.EventType, typeof(InventoryReleaseRequestedIntegrationEvent).FullName, StringComparison.Ordinal))
        {
            var integrationEvent = JsonSerializer.Deserialize<InventoryReleaseRequestedIntegrationEvent>(outboxMessage.Payload, SerializerOptions)
                ?? throw new JsonException("The inventory-release outbox payload was empty.");
            eventId = integrationEvent.EventId;
            publish = token => eventPublisher.PublishAsync(integrationEvent, token);
        }
        else
        {
            throw new InvalidOperationException($"Unsupported outbox event type '{outboxMessage.EventType}'.");
        }

        if (eventId != outboxMessage.Id)
            throw new JsonException("The outbox EventId does not match its message ID.");

        using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var heartbeatTask = RenewClaimUntilCancelledAsync(messageId, claimToken, linkedCancellation.Token);
        var publishTask = publish(linkedCancellation.Token);

        var completedTask = await Task.WhenAny(heartbeatTask, publishTask);
        if (completedTask == heartbeatTask)
        {
            linkedCancellation.Cancel();
            try { await publishTask; }
            catch (OperationCanceledException) { }
            catch (Exception) { }
            await heartbeatTask;
            throw new InvalidOperationException("Outbox message claim renewal stopped before publishing completed.");
        }

        try
        {
            await publishTask;
        }
        finally
        {
            linkedCancellation.Cancel();
            try { await heartbeatTask; }
            catch (OperationCanceledException) when (linkedCancellation.IsCancellationRequested) { }
        }

        return eventId;
    }

    private async Task RenewClaimUntilCancelledAsync(Guid messageId, Guid claimToken, CancellationToken cancellationToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(1, _options.ClaimLeaseSeconds / 3));
        while (true)
        {
            await Task.Delay(interval, cancellationToken);
            await using var dbContext = await contextFactory.CreateDbContextAsync(cancellationToken);
            var renewed = await dbContext.OutboxMessages
                .Where(message => message.Id == messageId &&
                                  message.ClaimToken == claimToken &&
                                  message.ProcessedAtUtc == null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(
                    message => message.ClaimExpiresAtUtc,
                    DateTime.UtcNow.AddSeconds(_options.ClaimLeaseSeconds)), cancellationToken);
            if (renewed != 1)
            {
                throw new InvalidOperationException("Outbox message claim was lost before publishing completed.");
            }
        }
    }

    private TimeSpan GetRetryDelay(int retryCount)
    {
        var exponent = Math.Min(Math.Max(0, retryCount - 1), 30);
        var seconds = Math.Min(
            _options.MaximumRetryDelaySeconds,
            (double)_options.InitialRetryDelaySeconds * Math.Pow(2, exponent));
        return TimeSpan.FromSeconds(seconds);
    }

    private static Guid? TryGetEventId(string payload)
    {
        try
        {
            using var document = JsonDocument.Parse(payload);
            return document.RootElement.TryGetProperty("eventId", out var eventId) && eventId.TryGetGuid(out var parsed)
                ? parsed
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
