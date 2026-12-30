using System.Text.Json;
using EShop.Contracts.Events;
using Microsoft.Extensions.Options;
using Ordering.Application.Interfaces;
using Ordering.Infrastructure.Options;

namespace Ordering.Infrastructure.Messaging;

public sealed class RabbitMqIntegrationEventPublisher(
    IRabbitMqMessagePublisher messagePublisher,
    IOptions<RabbitMqOptions> options) : IIntegrationEventPublisher
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
    private readonly RabbitMqOptions _options = options.Value;

    public Task PublishAsync(OrderCreatedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return PublishAsync(integrationEvent, integrationEvent.EventId, nameof(OrderCreatedIntegrationEvent),
            _options.OrderCreatedRoutingKey, cancellationToken);
    }

    public Task PublishAsync(InventoryReservationRequestedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return PublishAsync(integrationEvent, integrationEvent.EventId, nameof(InventoryReservationRequestedIntegrationEvent),
            _options.InventoryReservationRequestedRoutingKey, cancellationToken);
    }

    public Task PublishAsync(PaymentAuthorizationRequestedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return PublishAsync(integrationEvent, integrationEvent.EventId, nameof(PaymentAuthorizationRequestedIntegrationEvent),
            _options.PaymentAuthorizationRequestedRoutingKey, cancellationToken);
    }

    public Task PublishAsync(InventoryReleaseRequestedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return PublishAsync(integrationEvent, integrationEvent.EventId, nameof(InventoryReleaseRequestedIntegrationEvent),
            _options.InventoryReleaseRequestedRoutingKey, cancellationToken);
    }

    private Task PublishAsync<TEvent>(TEvent integrationEvent, Guid eventId, string eventType, string routingKey,
        CancellationToken cancellationToken)
    {
        if (eventId == Guid.Empty)
            throw new ArgumentException("Integration event ID is required.", nameof(integrationEvent));
        var body = JsonSerializer.SerializeToUtf8Bytes(integrationEvent, SerializerOptions);
        return messagePublisher.PublishAsync(
            _options.ExchangeName,
            routingKey,
            eventId,
            eventType,
            body,
            cancellationToken);
    }
}

/// <summary>Publishes a persistent RabbitMQ message and completes only after broker confirmation.</summary>
public interface IRabbitMqMessagePublisher
{
    Task PublishAsync(
        string exchange,
        string routingKey,
        Guid eventId,
        string eventType,
        ReadOnlyMemory<byte> body,
        CancellationToken cancellationToken);
}
