namespace Inventory.Infrastructure.Data.Entities;

public sealed class ProcessedIntegrationEvent
{
    private ProcessedIntegrationEvent()
    {
    }

    public ProcessedIntegrationEvent(Guid eventId)
    {
        if (eventId == Guid.Empty)
        {
            throw new ArgumentException("Event ID is required.", nameof(eventId));
        }

        EventId = eventId;
        ProcessedAtUtc = DateTimeOffset.UtcNow;
    }

    public Guid EventId { get; private set; }

    public DateTimeOffset ProcessedAtUtc { get; private set; }

    public string? ResultRoutingKey { get; private set; }

    public string? ResultEventType { get; private set; }

    public string? ResultPayload { get; private set; }

    public void StoreResult(string routingKey, string eventType, string payload)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(routingKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);
        ArgumentException.ThrowIfNullOrWhiteSpace(payload);
        ResultRoutingKey = routingKey;
        ResultEventType = eventType;
        ResultPayload = payload;
    }
}
