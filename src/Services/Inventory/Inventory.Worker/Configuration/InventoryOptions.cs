namespace Inventory.Worker.Configuration;

public sealed class InventoryOptions
{
    public const string SectionName = "Inventory";

    public string SimulateFailureForOrderId { get; set; } = string.Empty;
}
