namespace Ordering.Infrastructure.Data.Entities;

public sealed class ProcessedSagaEvent
{
    private ProcessedSagaEvent()
    {
    }

    public ProcessedSagaEvent(Guid eventId, DateTimeOffset processedAtUtc)
    {
        if (eventId == Guid.Empty)
            throw new ArgumentException("Event ID is required.", nameof(eventId));
        if (processedAtUtc.Offset != TimeSpan.Zero)
            throw new ArgumentException("Processed timestamp must use UTC.", nameof(processedAtUtc));

        EventId = eventId;
        ProcessedAtUtc = processedAtUtc;
    }

    public Guid EventId { get; private set; }

    public DateTimeOffset ProcessedAtUtc { get; private set; }
}
