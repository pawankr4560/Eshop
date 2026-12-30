namespace Notification.Infrastructure.Data.Entities;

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
}
