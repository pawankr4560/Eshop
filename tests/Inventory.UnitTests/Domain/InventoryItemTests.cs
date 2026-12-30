using Inventory.Domain.Entities;
using Xunit;

namespace Inventory.UnitTests.Domain;

public sealed class InventoryItemTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_AllowsExplicitInitialQuantityAndStartsWithNoReservations()
    {
        var item = InventoryItem.Create(5, 12, Now);

        Assert.Equal(5, item.ProductId);
        Assert.Equal(12, item.AvailableQuantity);
        Assert.Equal(0, item.ReservedQuantity);
        Assert.Equal(Now, item.CreatedAtUtc);
        Assert.Equal(Now, item.UpdatedAtUtc);
        Assert.Equal(0, item.Version);
    }

    [Fact]
    public void Create_RejectsInvalidProductIdNegativeStockAndNonUtcTimestamp()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => InventoryItem.Create(0, 1, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => InventoryItem.Create(1, -1, Now));
        Assert.Throws<ArgumentException>(() => InventoryItem.Create(1, 1, Now.ToOffset(TimeSpan.FromHours(1))));
    }

    [Fact]
    public void ReserveAndRelease_KeepQuantitiesNonNegativeAndIncrementVersion()
    {
        var item = InventoryItem.Create(5, 10, Now);
        item.Reserve(4, Now.AddMinutes(1));

        Assert.Equal(6, item.AvailableQuantity);
        Assert.Equal(4, item.ReservedQuantity);
        Assert.Equal(1, item.Version);

        item.Release(3, Now.AddMinutes(2));
        Assert.Equal(9, item.AvailableQuantity);
        Assert.Equal(1, item.ReservedQuantity);
        Assert.Equal(2, item.Version);
    }

    [Fact]
    public void AddStock_IncreasesAvailableQuantityAndRejectsOverflow()
    {
        var item = InventoryItem.Create(5, int.MaxValue - 1, Now);
        item.AddStock(1, Now.AddMinutes(1));
        Assert.Equal(int.MaxValue, item.AvailableQuantity);

        Assert.Throws<OverflowException>(() => item.AddStock(1, Now.AddMinutes(2)));
        Assert.Equal(int.MaxValue, item.AvailableQuantity);
    }

    [Fact]
    public void ReserveAndRelease_RejectInvalidQuantitiesAndInsufficientBalancesWithoutMutation()
    {
        var item = InventoryItem.Create(5, 2, Now);

        Assert.Throws<ArgumentOutOfRangeException>(() => item.Reserve(0, Now));
        Assert.Throws<InvalidOperationException>(() => item.Reserve(3, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => item.Release(0, Now));
        Assert.Throws<InvalidOperationException>(() => item.Release(1, Now));

        Assert.Equal(2, item.AvailableQuantity);
        Assert.Equal(0, item.ReservedQuantity);
        Assert.Equal(0, item.Version);
    }

    [Fact]
    public void Mutations_RejectTimestampsEarlierThanCreationOrPreviousUpdate()
    {
        var item = InventoryItem.Create(5, 2, Now);

        Assert.Throws<ArgumentOutOfRangeException>(() => item.AddStock(1, Now.AddTicks(-1)));
        item.AddStock(1, Now.AddMinutes(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => item.Reserve(1, Now.AddMinutes(1)));

        Assert.Equal(3, item.AvailableQuantity);
        Assert.Equal(0, item.ReservedQuantity);
        Assert.Equal(1, item.Version);
        Assert.Equal(Now.AddMinutes(2), item.UpdatedAtUtc);
    }
}
