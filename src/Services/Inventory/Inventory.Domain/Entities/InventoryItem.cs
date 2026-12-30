namespace Inventory.Domain.Entities;

public sealed class InventoryItem
{
    private InventoryItem()
    {
    }

    private InventoryItem(int productId, int availableQuantity, DateTimeOffset nowUtc)
    {
        ValidateProductId(productId);
        ValidateNonNegative(availableQuantity, nameof(availableQuantity));
        ValidateUtc(nowUtc, nameof(nowUtc));

        ProductId = productId;
        AvailableQuantity = availableQuantity;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public int ProductId { get; private set; }

    public int AvailableQuantity { get; private set; }

    public int ReservedQuantity { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>Application-managed optimistic concurrency version.</summary>
    public long Version { get; private set; }

    public static InventoryItem Create(int productId, int availableQuantity, DateTimeOffset nowUtc) =>
        new(productId, availableQuantity, nowUtc);

    public void AddStock(int quantity, DateTimeOffset nowUtc)
    {
        ValidatePositive(quantity, nameof(quantity));
        ValidateUpdateTimestamp(nowUtc, nameof(nowUtc));

        var availableQuantity = checked(AvailableQuantity + quantity);
        AvailableQuantity = availableQuantity;
        Touch(nowUtc);
    }

    public void Reserve(int quantity, DateTimeOffset nowUtc)
    {
        ValidatePositive(quantity, nameof(quantity));
        ValidateUpdateTimestamp(nowUtc, nameof(nowUtc));
        if (quantity > AvailableQuantity)
            throw new InvalidOperationException("Insufficient available stock.");

        var reservedQuantity = checked(ReservedQuantity + quantity);
        AvailableQuantity -= quantity;
        ReservedQuantity = reservedQuantity;
        Touch(nowUtc);
    }

    public void Release(int quantity, DateTimeOffset nowUtc)
    {
        ValidatePositive(quantity, nameof(quantity));
        ValidateUpdateTimestamp(nowUtc, nameof(nowUtc));
        if (quantity > ReservedQuantity)
            throw new InvalidOperationException("Cannot release more stock than is reserved.");

        var availableQuantity = checked(AvailableQuantity + quantity);
        AvailableQuantity = availableQuantity;
        ReservedQuantity -= quantity;
        Touch(nowUtc);
    }

    private void Touch(DateTimeOffset nowUtc)
    {
        UpdatedAtUtc = nowUtc;
        Version = checked(Version + 1);
    }

    private void ValidateUpdateTimestamp(DateTimeOffset nowUtc, string parameterName)
    {
        ValidateUtc(nowUtc, parameterName);
        if (nowUtc < CreatedAtUtc || nowUtc < UpdatedAtUtc)
            throw new ArgumentOutOfRangeException(parameterName, "Update timestamp cannot be earlier than the item's creation or previous update time.");
    }

    private static void ValidateProductId(int productId)
    {
        if (productId <= 0)
            throw new ArgumentOutOfRangeException(nameof(productId), "Product ID must be greater than zero.");
    }

    private static void ValidatePositive(int quantity, string parameterName)
    {
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(parameterName, "Quantity must be greater than zero.");
    }

    private static void ValidateNonNegative(int quantity, string parameterName)
    {
        if (quantity < 0)
            throw new ArgumentOutOfRangeException(parameterName, "Quantity cannot be negative.");
    }

    private static void ValidateUtc(DateTimeOffset value, string parameterName)
    {
        if (value.Offset != TimeSpan.Zero)
            throw new ArgumentException("Timestamp must use UTC (offset zero).", parameterName);
    }
}
