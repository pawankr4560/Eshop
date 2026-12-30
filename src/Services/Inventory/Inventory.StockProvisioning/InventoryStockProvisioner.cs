using Inventory.Domain.Entities;
using Inventory.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Inventory.StockProvisioning;

public enum InventoryStockProvisioningStatus
{
    Created,
    StockAdded,
    AlreadyExists,
    ProductNotFound,
    ConcurrentUpdate
}

public sealed record InventoryStockProvisioningResult(
    InventoryStockProvisioningStatus Status,
    int ProductId,
    int Quantity,
    int? AvailableQuantity = null);

public sealed class InventoryStockProvisioner(IDbContextFactory<InventoryDbContext> contextFactory)
{
    public async Task<InventoryStockProvisioningResult> ExecuteAsync(
        InventoryStockProvisioningCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.ProductId <= 0)
            throw new ArgumentOutOfRangeException(nameof(command), "ProductId must be a positive integer.");
        if (command.Quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(command), "Quantity must be a positive integer.");

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var item = await db.InventoryItems.SingleOrDefaultAsync(
            inventoryItem => inventoryItem.ProductId == command.ProductId,
            cancellationToken);

        if (command.Operation == InventoryStockProvisioningOperation.Create)
        {
            if (item is not null)
            {
                return new InventoryStockProvisioningResult(
                    InventoryStockProvisioningStatus.AlreadyExists,
                    command.ProductId,
                    command.Quantity);
            }

            var newItem = InventoryItem.Create(command.ProductId, command.Quantity, DateTimeOffset.UtcNow);
            db.InventoryItems.Add(newItem);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                await using var verificationDb = await contextFactory.CreateDbContextAsync(cancellationToken);
                if (await verificationDb.InventoryItems.AnyAsync(
                        inventoryItem => inventoryItem.ProductId == command.ProductId,
                        cancellationToken))
                {
                    return new InventoryStockProvisioningResult(
                        InventoryStockProvisioningStatus.AlreadyExists,
                        command.ProductId,
                        command.Quantity);
                }

                throw;
            }

            return new InventoryStockProvisioningResult(
                InventoryStockProvisioningStatus.Created,
                command.ProductId,
                command.Quantity,
                newItem.AvailableQuantity);
        }

        if (command.Operation != InventoryStockProvisioningOperation.AddStock)
            throw new ArgumentOutOfRangeException(nameof(command), "Unsupported stock provisioning operation.");

        if (item is null)
        {
            return new InventoryStockProvisioningResult(
                InventoryStockProvisioningStatus.ProductNotFound,
                command.ProductId,
                command.Quantity);
        }

        try
        {
            item.AddStock(command.Quantity, DateTimeOffset.UtcNow);
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new InventoryStockProvisioningResult(
                InventoryStockProvisioningStatus.ConcurrentUpdate,
                command.ProductId,
                command.Quantity);
        }
        catch (OverflowException)
        {
            throw new ArgumentOutOfRangeException(nameof(command), "Stock quantity exceeds the supported range.");
        }

        return new InventoryStockProvisioningResult(
            InventoryStockProvisioningStatus.StockAdded,
            command.ProductId,
            command.Quantity,
            item.AvailableQuantity);
    }
}
