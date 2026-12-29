using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Data.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Idempotency;

public sealed class ProcessedIntegrationEventExecutor(IDbContextFactory<InventoryDbContext> contextFactory)
    : IIdempotentEventExecutor
{
    private const string EventIdConstraintName = "PK_ProcessedIntegrationEvents";

    public async Task<EventExecutionResult> ExecuteOnceAsync(
        Guid eventId,
        Func<CancellationToken, Task> process,
        CancellationToken cancellationToken)
    {
        if (eventId == Guid.Empty)
        {
            throw new ArgumentException("Event ID is required.", nameof(eventId));
        }

        ArgumentNullException.ThrowIfNull(process);

        await using var dbContext = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        dbContext.ProcessedIntegrationEvents.Add(new ProcessedIntegrationEvent(eventId));
        try
        {
            // The unique primary key arbitrates concurrent deliveries. There is intentionally no read-before-insert check.
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsEventIdConstraintViolation(exception))
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return EventExecutionResult.AlreadyProcessed;
        }

        try
        {
            await process(cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return EventExecutionResult.Processed;
        }
        catch (Exception processingException)
        {
            try
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            catch (Exception rollbackException)
            {
                throw new AggregateException(
                    "Inventory event processing failed and its database transaction could not be rolled back.",
                    processingException,
                    rollbackException);
            }

            throw;
        }
    }

    private static bool IsEventIdConstraintViolation(DbUpdateException exception)
    {
        for (var current = exception.InnerException; current is not null; current = current.InnerException)
        {
            if (current is SqlException sqlException &&
                sqlException.Errors.Cast<SqlError>().Any(error =>
                    error.Number is 2601 or 2627 &&
                    error.Message.Contains(EventIdConstraintName, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }
}
