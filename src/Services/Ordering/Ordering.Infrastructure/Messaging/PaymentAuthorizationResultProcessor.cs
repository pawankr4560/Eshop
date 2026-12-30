using System.Text.Json;
using EShop.Contracts.Events;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Ordering.Domain.Enums;
using Ordering.Infrastructure.Data;
using Ordering.Infrastructure.Data.Entities;

namespace Ordering.Infrastructure.Messaging;

public interface IPaymentAuthorizationResultProcessor
{
    Task<SagaResultProcessingOutcome> ProcessAsync(
        PaymentAuthorizationSucceededIntegrationEvent result,
        CancellationToken cancellationToken);

    Task<SagaResultProcessingOutcome> ProcessAsync(
        PaymentAuthorizationFailedIntegrationEvent result,
        CancellationToken cancellationToken);
}

public sealed class PaymentAuthorizationResultProcessor(
    IDbContextFactory<OrderingDbContext> contextFactory) : IPaymentAuthorizationResultProcessor
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public Task<SagaResultProcessingOutcome> ProcessAsync(
        PaymentAuthorizationSucceededIntegrationEvent result,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(result);
        var validated = Validate(result);
        return ExecuteOnceAsync(validated.EventId, async (db, token) =>
        {
            var saga = await db.OrderSagas.SingleOrDefaultAsync(value => value.OrderId == validated.OrderId, token)
                ?? throw new InvalidOperationException("Payment authorization result has no matching Order Saga.");
            ValidatePaymentAttempt(saga, validated.OrderId, validated.PaymentAttemptId);

            var order = await db.Orders.Include(value => value.Items)
                .SingleOrDefaultAsync(value => value.OrderId == validated.OrderId, token)
                ?? throw new InvalidOperationException("Payment authorization result has no matching Order.");

            if (validated.AuthorizedAmount != order.TotalAmount)
                throw new InvalidOperationException("Authorized amount does not match the persisted Order total.");
            if (!string.Equals(validated.Currency, order.Currency, StringComparison.Ordinal))
                throw new InvalidOperationException("Authorized currency does not match the persisted Order currency.");

            if (saga.State != OrderSagaState.AwaitingPayment)
                return SagaResultProcessingOutcome.IgnoredLate;

            saga.RecordPaymentAuthorizationSucceeded(validated.PaymentAttemptId, DateTimeOffset.UtcNow);
            order.MarkPaymentAsPaid();
            if (saga.State == OrderSagaState.AwaitingOrderConfirmation)
            {
                order.Confirm();
                saga.RecordOrderConfirmed(DateTimeOffset.UtcNow);
            }

            return SagaResultProcessingOutcome.Applied;
        }, cancellationToken);
    }

    public Task<SagaResultProcessingOutcome> ProcessAsync(
        PaymentAuthorizationFailedIntegrationEvent result,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(result);
        var validated = Validate(result);
        return ExecuteOnceAsync(validated.EventId, async (db, token) =>
        {
            var saga = await db.OrderSagas.SingleOrDefaultAsync(value => value.OrderId == validated.OrderId, token)
                ?? throw new InvalidOperationException("Payment authorization result has no matching Order Saga.");
            ValidatePaymentAttempt(saga, validated.OrderId, validated.PaymentAttemptId);

            if (saga.State != OrderSagaState.AwaitingPayment)
                return SagaResultProcessingOutcome.IgnoredLate;

            var order = await db.Orders.SingleOrDefaultAsync(value => value.OrderId == validated.OrderId, token)
                ?? throw new InvalidOperationException("Payment authorization result has no matching Order.");
            var nowUtc = DateTimeOffset.UtcNow;
            var failure = validated.FailureReason is null
                ? validated.FailureCode
                : $"{validated.FailureCode}: {validated.FailureReason}";

            saga.RecordPaymentAuthorizationFailed(validated.PaymentAttemptId, failure, nowUtc);
            order.MarkPaymentAsFailed();
            order.Cancel();

            var releaseRequested = new InventoryReleaseRequestedIntegrationEvent(
                Guid.NewGuid(),
                order.OrderId,
                saga.ReservationId,
                $"Payment authorization failed: {failure}",
                nowUtc);
            db.OutboxMessages.Add(new OutboxMessage(
                releaseRequested.EventId,
                typeof(InventoryReleaseRequestedIntegrationEvent).FullName!,
                JsonSerializer.Serialize(releaseRequested, SerializerOptions),
                releaseRequested.OccurredAtUtc.UtcDateTime));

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

    private static PaymentAuthorizationSucceededIntegrationEvent Validate(
        PaymentAuthorizationSucceededIntegrationEvent result) =>
        new(result.EventId, result.OrderId, result.PaymentAttemptId, result.AuthorizedAmount,
            result.Currency, result.OccurredAtUtc, result.SchemaVersion);

    private static PaymentAuthorizationFailedIntegrationEvent Validate(
        PaymentAuthorizationFailedIntegrationEvent result) =>
        new(result.EventId, result.OrderId, result.PaymentAttemptId, result.FailureCode,
            result.FailureReason, result.OccurredAtUtc, result.SchemaVersion);

    private static void ValidatePaymentAttempt(Ordering.Domain.Entities.OrderSaga saga, Guid orderId, Guid paymentAttemptId)
    {
        if (saga.OrderId != orderId)
            throw new InvalidOperationException("Payment result OrderId does not match its Saga.");
        if (paymentAttemptId == Guid.Empty || saga.PaymentAttemptId != paymentAttemptId)
            throw new InvalidOperationException("Payment result PaymentAttemptId does not match the current Saga attempt.");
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
