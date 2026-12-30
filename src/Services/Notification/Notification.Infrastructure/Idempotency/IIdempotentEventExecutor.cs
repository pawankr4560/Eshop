namespace Notification.Infrastructure.Idempotency;

public enum EventExecutionResult
{
    Processed,
    AlreadyProcessed
}

public interface IIdempotentEventExecutor
{
    Task<EventExecutionResult> ExecuteOnceAsync(
        Guid eventId,
        Func<CancellationToken, Task> process,
        CancellationToken cancellationToken);
}
