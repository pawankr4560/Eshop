using System.Globalization;

namespace Inventory.StockProvisioning;

public enum InventoryStockProvisioningOperation
{
    Create,
    AddStock
}

public sealed record InventoryStockProvisioningCommand(
    InventoryStockProvisioningOperation Operation,
    int ProductId,
    int Quantity);

public static class InventoryStockProvisioningCommandParser
{
    public const string Usage = "Usage: Inventory.StockProvisioning <create|add-stock> <product-id> <quantity>";

    public static bool TryParse(
        IReadOnlyList<string> args,
        out InventoryStockProvisioningCommand? command,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(args);
        command = null;

        if (args.Count != 3)
        {
            error = Usage;
            return false;
        }

        InventoryStockProvisioningOperation operation;
        if (string.Equals(args[0], "create", StringComparison.OrdinalIgnoreCase))
        {
            operation = InventoryStockProvisioningOperation.Create;
        }
        else if (string.Equals(args[0], "add-stock", StringComparison.OrdinalIgnoreCase))
        {
            operation = InventoryStockProvisioningOperation.AddStock;
        }
        else
        {
            error = "Operation must be 'create' or 'add-stock'.";
            return false;
        }

        if (!int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var productId) || productId <= 0)
        {
            error = "ProductId must be a positive integer.";
            return false;
        }

        if (!int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var quantity) || quantity <= 0)
        {
            error = "Quantity must be a positive integer.";
            return false;
        }

        command = new InventoryStockProvisioningCommand(operation, productId, quantity);
        error = string.Empty;
        return true;
    }
}
