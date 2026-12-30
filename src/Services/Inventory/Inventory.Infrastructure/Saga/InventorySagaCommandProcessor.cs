using System.Text.Json;
using EShop.Contracts.Events;
using Inventory.Domain.Entities;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Data.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Saga;

public sealed record InventorySagaCommandResult(string RoutingKey, string EventType, string Payload);

public interface IInventorySagaCommandProcessor
{
    Task<InventorySagaCommandResult> ReserveAsync(
        InventoryReservationRequestedIntegrationEvent command,
        CancellationToken cancellationToken);

    Task<InventorySagaCommandResult> ReleaseAsync(
        InventoryReleaseRequestedIntegrationEvent command,
        CancellationToken cancellationToken);
}

/// <summary>
/// Applies an inventory command and stores its reply beside the incoming EventId receipt.
/// A reply can therefore be republished if RabbitMQ publication fails after the DB commit.
/// </summary>
public sealed class InventorySagaCommandProcessor(IDbContextFactory<InventoryDbContext> contextFactory)
    : IInventorySagaCommandProcessor
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public Task<InventorySagaCommandResult> ReserveAsync(
        InventoryReservationRequestedIntegrationEvent command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ExecuteOnceAsync(command.EventId, async (db, token) =>
        {
            var requestedItems = command.Items
                .Select(item => (item.ProductId, item.Quantity))
                .OrderBy(item => item.ProductId)
                .ToArray();

            var reservationById = await db.InventoryReservations
                .Include(reservation => reservation.Items)
                .SingleOrDefaultAsync(reservation => reservation.ReservationId == command.ReservationId, token);
            var reservationByOrder = await db.InventoryReservations
                .Include(reservation => reservation.Items)
                .SingleOrDefaultAsync(reservation => reservation.OrderId == command.OrderId, token);

            if (reservationById is not null || reservationByOrder is not null)
            {
                var sameReservation = reservationById is not null &&
                    reservationByOrder is not null &&
                    reservationById.ReservationId == reservationByOrder.ReservationId;
                var existingReservation = reservationById ?? reservationByOrder!;
                var sameOperation = sameReservation &&
                    existingReservation.ReservationId == command.ReservationId &&
                    existingReservation.OrderId == command.OrderId &&
                    existingReservation.Status == Inventory.Domain.Enums.InventoryReservationStatus.Reserved &&
                    existingReservation.Items.Count == requestedItems.Length &&
                    existingReservation.Items.OrderBy(item => item.ProductId)
                        .Select(item => (item.ProductId, item.Quantity))
                        .SequenceEqual(requestedItems);

                return sameOperation
                    ? CreateResult(new InventoryReservationSucceededIntegrationEvent(
                        Guid.NewGuid(), command.OrderId, command.ReservationId, DateTimeOffset.UtcNow))
                    : CreateResult(new InventoryReservationFailedIntegrationEvent(
                        Guid.NewGuid(), command.OrderId, command.ReservationId,
                        "RESERVATION_CONFLICT", "Reservation or order ID is already associated with different reservation data.",
                        DateTimeOffset.UtcNow));
            }

            var productIds = requestedItems.Select(item => item.ProductId).ToArray();
            var inventoryItems = await db.InventoryItems
                .Where(item => productIds.Contains(item.ProductId))
                .OrderBy(item => item.ProductId)
                .ToListAsync(token);
            if (inventoryItems.Count != requestedItems.Length)
            {
                return CreateResult(new InventoryReservationFailedIntegrationEvent(
                    Guid.NewGuid(), command.OrderId, command.ReservationId,
                    "PRODUCT_NOT_FOUND", "One or more products are not present in inventory.", DateTimeOffset.UtcNow));
            }

            var inventoryById = inventoryItems.ToDictionary(item => item.ProductId);
            var unavailableProduct = requestedItems.FirstOrDefault(item =>
                inventoryById[item.ProductId].AvailableQuantity < item.Quantity);
            if (unavailableProduct != default)
            {
                return CreateResult(new InventoryReservationFailedIntegrationEvent(
                    Guid.NewGuid(), command.OrderId, command.ReservationId,
                    "INSUFFICIENT_STOCK", $"Insufficient available stock for product {unavailableProduct.ProductId}.",
                    DateTimeOffset.UtcNow));
            }

            var nowUtc = DateTimeOffset.UtcNow;
            foreach (var item in requestedItems)
            {
                inventoryById[item.ProductId].Reserve(item.Quantity, nowUtc);
            }

            db.InventoryReservations.Add(InventoryReservation.Create(
                command.ReservationId, command.OrderId, requestedItems, nowUtc));

            return CreateResult(new InventoryReservationSucceededIntegrationEvent(
                Guid.NewGuid(), command.OrderId, command.ReservationId, DateTimeOffset.UtcNow));
        }, cancellationToken);
    }

    public Task<InventorySagaCommandResult> ReleaseAsync(
        InventoryReleaseRequestedIntegrationEvent command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ExecuteOnceAsync(command.EventId, async (db, token) =>
        {
            var reservation = await db.InventoryReservations
                .Include(value => value.Items)
                .SingleOrDefaultAsync(value => value.ReservationId == command.ReservationId, token);

            if (reservation is null)
            {
                return CreateResult(new InventoryReleaseFailedIntegrationEvent(
                    Guid.NewGuid(), command.OrderId, command.ReservationId,
                    "RESERVATION_NOT_FOUND", "The inventory reservation was not found.", DateTimeOffset.UtcNow));
            }

            if (reservation.OrderId != command.OrderId)
            {
                return CreateResult(new InventoryReleaseFailedIntegrationEvent(
                    Guid.NewGuid(), command.OrderId, command.ReservationId,
                    "ORDER_MISMATCH", "The reservation does not belong to the supplied order.", DateTimeOffset.UtcNow));
            }

            if (reservation.Status == Inventory.Domain.Enums.InventoryReservationStatus.Released)
            {
                return CreateResult(new InventoryReleasedIntegrationEvent(
                    Guid.NewGuid(), command.OrderId, command.ReservationId, DateTimeOffset.UtcNow));
            }

            var productIds = reservation.Items.Select(item => item.ProductId).ToArray();
            var inventoryItems = await db.InventoryItems
                .Where(item => productIds.Contains(item.ProductId))
                .OrderBy(item => item.ProductId)
                .ToListAsync(token);
            if (inventoryItems.Count != reservation.Items.Count)
            {
                return CreateResult(new InventoryReleaseFailedIntegrationEvent(
                    Guid.NewGuid(), command.OrderId, command.ReservationId,
                    "INVENTORY_ITEM_NOT_FOUND", "One or more reserved inventory items are missing.", DateTimeOffset.UtcNow));
            }

            var inventoryById = inventoryItems.ToDictionary(item => item.ProductId);
            var nowUtc = DateTimeOffset.UtcNow;
            foreach (var item in reservation.Items.OrderBy(item => item.ProductId))
            {
                inventoryById[item.ProductId].Release(item.Quantity, nowUtc);
            }
            reservation.Release(nowUtc);

            return CreateResult(new InventoryReleasedIntegrationEvent(
                Guid.NewGuid(), command.OrderId, command.ReservationId, DateTimeOffset.UtcNow));
        }, cancellationToken);
    }

    private async Task<InventorySagaCommandResult> ExecuteOnceAsync(
        Guid eventId,
        Func<InventoryDbContext, CancellationToken, Task<InventorySagaCommandResult>> process,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            try
            {
                var receipt = new ProcessedIntegrationEvent(eventId);
                db.ProcessedIntegrationEvents.Add(receipt);
                // Insert first so the database's unique EventId key arbitrates concurrent deliveries.
                await db.SaveChangesAsync(cancellationToken);

                var result = await process(db, cancellationToken);
                receipt.StoreResult(result.RoutingKey, result.EventType, result.Payload);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return result;
            }
            catch (DbUpdateException exception) when (IsEventIdConstraintViolation(exception))
            {
                await transaction.RollbackAsync(CancellationToken.None);
                throw new ProcessedCommandAlreadyExistsException();
            }
            catch (ProcessedCommandAlreadyExistsException)
            {
                throw;
            }
            catch
            {
                await transaction.RollbackAsync(CancellationToken.None);
                throw;
            }
        }
        catch (ProcessedCommandAlreadyExistsException)
        {
            return await ReadStoredResultAsync(eventId, cancellationToken);
        }
    }

    private async Task<InventorySagaCommandResult> ReadStoredResultAsync(Guid eventId, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var receipt = await db.ProcessedIntegrationEvents.AsNoTracking()
            .SingleOrDefaultAsync(value => value.EventId == eventId, cancellationToken);
        if (receipt is null || receipt.ResultRoutingKey is null || receipt.ResultEventType is null || receipt.ResultPayload is null)
        {
            throw new InvalidOperationException("The processed command receipt has no persisted result event.");
        }

        return new InventorySagaCommandResult(receipt.ResultRoutingKey, receipt.ResultEventType, receipt.ResultPayload);
    }

    private static InventorySagaCommandResult CreateResult<TEvent>(TEvent result)
    {
        var routingKey = result switch
        {
            InventoryReservationSucceededIntegrationEvent => "inventory.reservation.succeeded",
            InventoryReservationFailedIntegrationEvent => "inventory.reservation.failed",
            InventoryReleasedIntegrationEvent => "inventory.released",
            InventoryReleaseFailedIntegrationEvent => "inventory.release.failed",
            _ => throw new ArgumentOutOfRangeException(nameof(result))
        };

        return new InventorySagaCommandResult(
            routingKey,
            typeof(TEvent).Name,
            JsonSerializer.Serialize(result, SerializerOptions));
    }

    private static bool IsEventIdConstraintViolation(DbUpdateException exception)
    {
        for (var current = exception.InnerException; current is not null; current = current.InnerException)
        {
            if (current is SqlException sqlException &&
                sqlException.Errors.Cast<SqlError>().Any(error =>
                    error.Number is 2601 or 2627 &&
                    error.Message.Contains("PK_ProcessedIntegrationEvents", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            var normalizedMessage = current.Message.Replace("\"", string.Empty, StringComparison.Ordinal);
            if (normalizedMessage.Contains("UNIQUE constraint failed: ProcessedIntegrationEvents.EventId", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private sealed class ProcessedCommandAlreadyExistsException : Exception;
}
