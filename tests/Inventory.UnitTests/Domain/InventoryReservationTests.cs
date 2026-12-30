using Inventory.Domain.Entities;
using Inventory.Domain.Enums;
using Xunit;

namespace Inventory.UnitTests.Domain;

public sealed class InventoryReservationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid ReservationId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid OrderId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    [Fact]
    public void Create_PreservesOrderAndReservationItemDetails()
    {
        var reservation = Create();

        Assert.Equal(ReservationId, reservation.ReservationId);
        Assert.Equal(OrderId, reservation.OrderId);
        Assert.Equal(InventoryReservationStatus.Reserved, reservation.Status);
        var items = reservation.Items.OrderBy(item => item.ProductId).ToArray();
        Assert.Collection(items,
            item => { Assert.Equal(2, item.ProductId); Assert.Equal(3, item.Quantity); },
            item => { Assert.Equal(5, item.ProductId); Assert.Equal(1, item.Quantity); });
    }

    [Fact]
    public void Create_RejectsEmptyIdsEmptyItemsInvalidValuesAndDuplicates()
    {
        Assert.Throws<ArgumentException>(() => InventoryReservation.Create(Guid.Empty, OrderId, [(1, 1)], Now));
        Assert.Throws<ArgumentException>(() => InventoryReservation.Create(ReservationId, Guid.Empty, [(1, 1)], Now));
        Assert.Throws<ArgumentException>(() => InventoryReservation.Create(ReservationId, OrderId, [], Now));
        Assert.Throws<ArgumentException>(() => InventoryReservation.Create(ReservationId, OrderId, [(0, 1)], Now));
        Assert.Throws<ArgumentException>(() => InventoryReservation.Create(ReservationId, OrderId, [(1, 0)], Now));
        Assert.Throws<ArgumentException>(() => InventoryReservation.Create(ReservationId, OrderId, [(1, 1), (1, 2)], Now));
        Assert.Throws<ArgumentException>(() => InventoryReservation.Create(ReservationId, OrderId, [(1, 1)], Now.ToOffset(TimeSpan.FromHours(1))));
    }

    [Fact]
    public void Release_TransitionsOnceAndRejectsRepeatedRelease()
    {
        var reservation = Create();
        var releasedAt = Now.AddMinutes(1);

        reservation.Release(releasedAt);

        Assert.Equal(InventoryReservationStatus.Released, reservation.Status);
        Assert.Equal(releasedAt, reservation.UpdatedAtUtc);
        Assert.Equal(1, reservation.Version);
        Assert.Throws<InvalidOperationException>(() => reservation.Release(releasedAt.AddMinutes(1)));
        Assert.Equal(1, reservation.Version);
    }

    [Fact]
    public void Release_RejectsTimestampEarlierThanCreationOrPreviousUpdate()
    {
        var reservation = Create();

        Assert.Throws<ArgumentOutOfRangeException>(() => reservation.Release(Now.AddTicks(-1)));

        Assert.Equal(InventoryReservationStatus.Reserved, reservation.Status);
        Assert.Equal(Now, reservation.UpdatedAtUtc);
        Assert.Equal(0, reservation.Version);
    }

    private static InventoryReservation Create() => InventoryReservation.Create(
        ReservationId,
        OrderId,
        [(5, 1), (2, 3)],
        Now);
}
