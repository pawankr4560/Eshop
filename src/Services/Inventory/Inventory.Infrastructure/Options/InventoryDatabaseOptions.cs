namespace Inventory.Infrastructure.Options;

public sealed class InventoryDatabaseOptions
{
    public const string ConnectionStringName = "InventoryConnection";

    public string ConnectionString { get; set; } = string.Empty;
}
