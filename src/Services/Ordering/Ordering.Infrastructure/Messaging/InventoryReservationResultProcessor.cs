using System.Text.Json;
using EShop.Contracts.Events;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Ordering.Domain.Enums;
using Ordering.Infrastructure.Data;
using Ordering.Infrastructure.Data.Entities;

namespace Ordering.Infrastructure.Messaging;

public enum SagaResultProcessingOutcome
{
    Applied,
    IgnoredLate,
    AlreadyProcessed
}

public interface IInventoryReservationResultProcessor
{
    Task<SagaResultProcessingOutcome> ProcessAsync(
        InventoryReservationSucceededIntegrationEvent result,
        CancellationToken cancellationToken);

    Task<SagaResultProcessingOutcome> ProcessAsync(
        InventoryReservationFailedIntegrationEvent result,
        CancellationToken cancellationToken);
}

public sealed class InventoryReservationResultProcessor(
    IDbContextFactory<OrderingDbContext> contextFactory) : IInventoryReservationResultProcessor
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public Task<SagaResultProcessingOutcome> ProcessAsync(
        InventoryReservationSucceededIntegrationEvent result,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(result);
        return ExecuteOnceAsync(result.EventId, async (db, token) =>
        {
            var saga = await db.OrderSagas.SingleOrDefaultAsync(value => value.OrderId == result.OrderId, token)
                ?? throw new InvalidOperationException("Inventory reservation result has no matching Order Saga.");
            ValidateOperation(saga, result.OrderId, result.ReservationId);

            if (saga.State != OrderSagaState.AwaitingInventoryReservation)
                return SagaResultProcessingOutcome.IgnoredLate;

            saga.RecordInventoryReservationSucceeded(result.ReservationId, DateTimeOffset.UtcNow);
            if (saga.State == OrderSagaState.AwaitingPayment)
            {
                var order = await db.Orders
                    .Include(value => value.Items)
                    .SingleAsync(value => value.OrderId == result.OrderId, token);
                var paymentRequested = new PaymentAuthorizationRequestedIntegrationEvent(
                    Guid.NewGuid(),
                    order.OrderId,
                    saga.PaymentAttemptId,
                    order.TotalAmount,
                    order.Currency,
                    DateTimeOffset.UtcNow);
                db.OutboxMessages.Add(CreateOutboxMessage(paymentRequested, typeof(PaymentAuthorizationRequestedIntegrationEvent)));
            }

            return SagaResultProcessingOutcome.Applied;
        }, cancellationToken);
    }

    public Task<SagaResultProcessingOutcome> ProcessAsync(
        InventoryReservationFailedIntegrationEvent result,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(result);
        return ExecuteOnceAsync(result.EventId, async (db, token) =>
        {
            var saga = await db.OrderSagas.SingleOrDefaultAsync(value => value.OrderId == result.OrderId, token)
                ?? throw new InvalidOperationException("Inventory reservation result has no matching Order Saga.");
            ValidateOperation(saga, result.OrderId, result.ReservationId);

            if (saga.State != OrderSagaState.AwaitingInventoryReservation)
                return SagaResultProcessingOutcome.IgnoredLate;

            var failure = result.FailureReason is null
                ? result.FailureCode
                : $"{result.FailureCode}: {result.FailureReason}";
            saga.RecordInventoryReservationFailed(result.ReservationId, failure, DateTimeOffset.UtcNow);
            var order = await db.Orders.SingleAsync(value => value.OrderId == result.OrderId, token);
            if (order.OrderStatus is Ordering.Domain.Enums.OrderStatus.Pending or Ordering.Domain.Enums.OrderStatus.Confirmed)
                order.Cancel();

            return SagaResultProcessingOutcome.Applied;
        }, cancellationToken);
    }

    private async Task<SagaResultProcessingOutcome> ExecuteOnceAsync(
        Guid eventId,
        Func<OrderingDbContext, CancellationToken, Task<SagaResultProcessingOutcome>> process,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            try
            {
                db.ProcessedSagaEvents.Add(new ProcessedSagaEvent(eventId, DateTimeOffset.UtcNow));
                await db.SaveChangesAsync(cancellationToken);

                var outcome = await process(db, cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return outcome;
            }
            catch (DbUpdateException exception) when (IsEventIdConstraintViolation(exception))
            {
                await transaction.RollbackAsync(CancellationToken.None);
                throw new DuplicateSagaResultException();
            }
            catch (DuplicateSagaResultException)
            {
                throw;
            }
            catch
            {
                await transaction.RollbackAsync(CancellationToken.None);
                throw;
            }
        }
        catch (DuplicateSagaResultException)
        {
            return SagaResultProcessingOutcome.AlreadyProcessed;
        }
    }

    private static void ValidateOperation(Ordering.Domain.Entities.OrderSaga saga, Guid orderId, Guid reservationId)
    {
        if (saga.OrderId != orderId)
            throw new InvalidOperationException("Inventory result OrderId does not match its Saga.");
        if (reservationId == Guid.Empty || saga.ReservationId != reservationId)
            throw new InvalidOperationException("Inventory result ReservationId does not match its Saga.");
    }

    private static OutboxMessage CreateOutboxMessage<TEvent>(TEvent integrationEvent, Type eventType)
    {
        var (eventId, occurredAtUtc) = integrationEvent switch
        {
            PaymentAuthorizationRequestedIntegrationEvent payment => (payment.EventId, payment.OccurredAtUtc),
            _ => throw new ArgumentOutOfRangeException(nameof(integrationEvent))
        };
        return new OutboxMessage(
            eventId,
            eventType.FullName!,
            JsonSerializer.Serialize(integrationEvent, integrationEvent!.GetType(), SerializerOptions),
            occurredAtUtc.UtcDateTime);
    }

    private static bool IsEventIdConstraintViolation(DbUpdateException exception)
    {
        for (var current = exception.InnerException; current is not null; current = current.InnerException)
        {
            if (current is SqlException sqlException && sqlException.Errors.Cast<SqlError>().Any(error =>
                    error.Number is 2601 or 2627 &&
                    error.Message.Contains("PK_ProcessedSagaEvents", StringComparison.OrdinalIgnoreCase)))
                return true;

            if (current.Message.Replace("\"", string.Empty, StringComparison.Ordinal)
                .Contains("UNIQUE constraint failed: ProcessedSagaEvents.EventId", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private sealed class DuplicateSagaResultException : Exception;
}
