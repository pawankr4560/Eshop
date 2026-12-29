using System.Text.Json;
using EShop.Contracts.Events;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Payment.Infrastructure.Data;
using Payment.Infrastructure.Data.Entities;
using Payment.Infrastructure.Options;

namespace Payment.Infrastructure.Authorization;

public sealed class PaymentAuthorizationProcessor(
    IDbContextFactory<PaymentDbContext> contextFactory,
    IOptions<PaymentSimulationOptions> simulationOptions,
    IOptions<PaymentRoutingOptions> routingOptions) : IPaymentAuthorizationProcessor
{
    private const string EventIdConstraintName = "PK_PaymentRequestReceipts";
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
    private readonly PaymentSimulationOptions _simulationOptions = simulationOptions.Value;
    private readonly PaymentRoutingOptions _routingOptions = routingOptions.Value;

    public async Task<PaymentAuthorizationProcessingResult> ProcessAsync(
        PaymentAuthorizationRequestedIntegrationEvent request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var validatedRequest = ValidateRequest(request);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var receipt = new PaymentRequestReceipt(
            validatedRequest.EventId,
            validatedRequest.OrderId,
            validatedRequest.PaymentAttemptId,
            validatedRequest.Amount,
            validatedRequest.Currency,
            validatedRequest.OccurredAtUtc,
            validatedRequest.SchemaVersion,
            DateTimeOffset.UtcNow);
        db.PaymentRequestReceipts.Add(receipt);

        try
        {
            // The unique EventId primary key arbitrates concurrent requests without a racy read-before-insert.
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsEventIdConstraintViolation(exception))
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return await ReturnExistingResultAsync(validatedRequest, cancellationToken);
        }

        try
        {
            var result = CreateResult(validatedRequest);
            receipt.StoreResult(result.EventType, result.Payload, result.RoutingKey, DateTimeOffset.UtcNow);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    private async Task<PaymentAuthorizationProcessingResult> ReturnExistingResultAsync(
        PaymentAuthorizationRequestedIntegrationEvent request,
        CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var existing = await db.PaymentRequestReceipts.AsNoTracking()
            .SingleOrDefaultAsync(receipt => receipt.EventId == request.EventId, cancellationToken);
        if (existing is null)
            throw new InvalidOperationException("A duplicate payment request key conflict occurred, but no receipt could be loaded.");

        if (existing.OrderId != request.OrderId ||
            existing.PaymentAttemptId != request.PaymentAttemptId ||
            existing.Amount != request.Amount ||
            !string.Equals(existing.Currency, request.Currency, StringComparison.Ordinal) ||
            existing.OccurredAtUtc != request.OccurredAtUtc ||
            existing.SchemaVersion != request.SchemaVersion)
        {
            throw new InvalidPaymentRequestDuplicateException(request.EventId);
        }

        if (existing.ProcessingStatus != PaymentRequestProcessingStatus.Processed ||
            string.IsNullOrWhiteSpace(existing.ResultEventType) ||
            string.IsNullOrWhiteSpace(existing.ResultPayload) ||
            string.IsNullOrWhiteSpace(existing.ResultRoutingKey))
        {
            throw new InvalidOperationException("The existing payment request receipt does not contain a completed result.");
        }

        return new PaymentAuthorizationProcessingResult(
            existing.ResultEventType,
            existing.ResultPayload,
            existing.ResultRoutingKey);
    }

    private PaymentAuthorizationProcessingResult CreateResult(PaymentAuthorizationRequestedIntegrationEvent request)
    {
        var resultEventId = Guid.NewGuid();
        if (_simulationOptions.DeclinePayments)
        {
            var declined = new PaymentAuthorizationFailedIntegrationEvent(
                resultEventId,
                request.OrderId,
                request.PaymentAttemptId,
                _simulationOptions.FailureCode,
                _simulationOptions.FailureReason,
                DateTimeOffset.UtcNow);
            return new PaymentAuthorizationProcessingResult(
                nameof(PaymentAuthorizationFailedIntegrationEvent),
                JsonSerializer.Serialize(declined, SerializerOptions),
                _routingOptions.PaymentAuthorizationFailedRoutingKey);
        }

        var authorized = new PaymentAuthorizationSucceededIntegrationEvent(
            resultEventId,
            request.OrderId,
            request.PaymentAttemptId,
            request.Amount,
            request.Currency,
            DateTimeOffset.UtcNow);
        return new PaymentAuthorizationProcessingResult(
            nameof(PaymentAuthorizationSucceededIntegrationEvent),
            JsonSerializer.Serialize(authorized, SerializerOptions),
            _routingOptions.PaymentAuthorizationSucceededRoutingKey);
    }

    private static PaymentAuthorizationRequestedIntegrationEvent ValidateRequest(
        PaymentAuthorizationRequestedIntegrationEvent request) =>
        // Reconstructing through the contract constructor applies its ID, amount, currency,
        // timestamp, and schema-version validation to every request entering this service.
        new(
            request.EventId,
            request.OrderId,
            request.PaymentAttemptId,
            request.Amount,
            request.Currency,
            request.OccurredAtUtc,
            request.SchemaVersion);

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

            if (current.Message.Contains("UNIQUE constraint failed: PaymentRequestReceipts.EventId", StringComparison.OrdinalIgnoreCase) ||
                current.Message.Contains(EventIdConstraintName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
