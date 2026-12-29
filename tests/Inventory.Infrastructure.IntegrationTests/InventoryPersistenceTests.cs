using Inventory.Domain.Entities;
using Inventory.Domain.Enums;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Data.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.IntegrationTests;

public sealed class InventoryPersistenceTests
{
    [Fact]
    public async Task InventoryAndReservation_PersistWithItemsAndKeepExistingReceiptStorage()
    {
        await using var fixture = await Fixture.CreateAsync();
        var productId = 13;
        var orderId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();
        var eventId = Guid.NewGuid();
        var nowUtc = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

        await using (var context = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            context.InventoryItems.Add(InventoryItem.Create(productId, 20, nowUtc));
            context.InventoryItems.Add(InventoryItem.Create(17, 7, nowUtc));
            context.InventoryReservations.Add(InventoryReservation.Create(
                reservationId,
                orderId,
                [(productId, 4), (17, 2)],
                nowUtc));
            context.ProcessedIntegrationEvents.Add(new ProcessedIntegrationEvent(eventId));
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var inventoryItem = await verify.InventoryItems.SingleAsync(item => item.ProductId == productId, TestContext.Current.CancellationToken);
        var reservation = await verify.InventoryReservations
            .Include(value => value.Items)
            .SingleAsync(TestContext.Current.CancellationToken);

        Assert.Equal(20, inventoryItem.AvailableQuantity);
        Assert.Equal(0, inventoryItem.ReservedQuantity);
        Assert.Equal(orderId, reservation.OrderId);
        Assert.Equal(InventoryReservationStatus.Reserved, reservation.Status);
        Assert.Equal(2, reservation.Items.Count);
        Assert.Equal(eventId, (await verify.ProcessedIntegrationEvents.SingleAsync(TestContext.Current.CancellationToken)).EventId);
    }

    [Fact]
    public async Task InventoryItem_ConcurrentUpdatesRejectStaleContext()
    {
        await using var fixture = await Fixture.CreateAsync();
        var nowUtc = DateTimeOffset.UtcNow;
        await using (var seed = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            seed.InventoryItems.Add(InventoryItem.Create(23, 10, nowUtc));
            await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var first = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        await using var second = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var firstItem = await first.InventoryItems.SingleAsync(TestContext.Current.CancellationToken);
        var staleItem = await second.InventoryItems.SingleAsync(TestContext.Current.CancellationToken);

        firstItem.Reserve(2, nowUtc.AddSeconds(1));
        staleItem.Reserve(3, nowUtc.AddSeconds(2));

        await first.SaveChangesAsync(TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            second.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task InventoryReservations_DatabaseRejectsDuplicateReservationId()
    {
        await using var fixture = await Fixture.CreateAsync();
        var reservationId = Guid.NewGuid();
        var firstOrderId = Guid.NewGuid();
        var secondOrderId = Guid.NewGuid();
        await using (var seed = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            seed.InventoryItems.Add(InventoryItem.Create(31, 8, DateTimeOffset.UtcNow));
            seed.InventoryReservations.Add(InventoryReservation.Create(reservationId, firstOrderId, [(31, 1)], DateTimeOffset.UtcNow));
            await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var duplicate = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            duplicate.InventoryReservations.Add(InventoryReservation.Create(reservationId, secondOrderId, [(31, 2)], DateTimeOffset.UtcNow));
            await Assert.ThrowsAsync<DbUpdateException>(() => duplicate.SaveChangesAsync(TestContext.Current.CancellationToken));
        }

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, await verify.InventoryReservations.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task InventoryReservations_DatabaseRejectsDuplicateOrderId()
    {
        await using var fixture = await Fixture.CreateAsync();
        var orderId = Guid.NewGuid();
        await using (var seed = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            seed.InventoryItems.Add(InventoryItem.Create(37, 8, DateTimeOffset.UtcNow));
            seed.InventoryReservations.Add(InventoryReservation.Create(Guid.NewGuid(), orderId, [(37, 1)], DateTimeOffset.UtcNow));
            await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var duplicate = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            duplicate.InventoryReservations.Add(InventoryReservation.Create(Guid.NewGuid(), orderId, [(37, 2)], DateTimeOffset.UtcNow));
            await Assert.ThrowsAsync<DbUpdateException>(() => duplicate.SaveChangesAsync(TestContext.Current.CancellationToken));
        }

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, await verify.InventoryReservations.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task InventoryReservation_ConcurrentUpdatesRejectStaleContext()
    {
        await using var fixture = await Fixture.CreateAsync();
        var reservationId = Guid.NewGuid();
        await SeedReservationAsync(fixture, reservationId, Guid.NewGuid(), [(41, 2)]);

        await using var first = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        await using var second = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var firstReservation = await first.InventoryReservations.SingleAsync(TestContext.Current.CancellationToken);
        var staleReservation = await second.InventoryReservations.SingleAsync(TestContext.Current.CancellationToken);
        var nowUtc = DateTimeOffset.UtcNow;
        firstReservation.Release(nowUtc.AddSeconds(1));
        staleReservation.Release(nowUtc.AddSeconds(2));

        await first.SaveChangesAsync(TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            second.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReleasedReservation_PersistsStatusAndOriginalItemLines()
    {
        await using var fixture = await Fixture.CreateAsync();
        var reservationId = Guid.NewGuid();
        await SeedReservationAsync(fixture, reservationId, Guid.NewGuid(), [(43, 3), (47, 2)]);

        await using (var update = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            var reservation = await update.InventoryReservations.SingleAsync(TestContext.Current.CancellationToken);
            reservation.Release(reservation.UpdatedAtUtc.AddMinutes(1));
            await update.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var reloaded = await verify.InventoryReservations
            .Include(reservation => reservation.Items)
            .SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(InventoryReservationStatus.Released, reloaded.Status);
        Assert.Collection(reloaded.Items.OrderBy(item => item.ProductId),
            item => { Assert.Equal(43, item.ProductId); Assert.Equal(3, item.Quantity); },
            item => { Assert.Equal(47, item.ProductId); Assert.Equal(2, item.Quantity); });
    }

    [Fact]
    public async Task DeletingReservationWithItems_IsRejectedAndKeepsHistory()
    {
        await using var fixture = await Fixture.CreateAsync();
        var reservationId = Guid.NewGuid();
        await SeedReservationAsync(fixture, reservationId, Guid.NewGuid(), [(53, 3), (59, 1)]);

        await using (var delete = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            var reservation = await delete.InventoryReservations.SingleAsync(TestContext.Current.CancellationToken);
            delete.InventoryReservations.Remove(reservation);
            await Assert.ThrowsAsync<DbUpdateException>(() => delete.SaveChangesAsync(TestContext.Current.CancellationToken));
        }

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var retained = await verify.InventoryReservations
            .Include(reservation => reservation.Items)
            .SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(reservationId, retained.ReservationId);
        Assert.Equal(2, retained.Items.Count);
    }

    private static async Task SeedReservationAsync(
        Fixture fixture,
        Guid reservationId,
        Guid orderId,
        (int ProductId, int Quantity)[] items)
    {
        var nowUtc = DateTimeOffset.UtcNow;
        await using var context = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        foreach (var productId in items.Select(item => item.ProductId))
            context.InventoryItems.Add(InventoryItem.Create(productId, 20, nowUtc));
        context.InventoryReservations.Add(InventoryReservation.Create(reservationId, orderId, items, nowUtc));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;

        private Fixture(SqliteConnection connection, IDbContextFactory<InventoryDbContext> factory)
        {
            _connection = connection;
            Factory = factory;
        }

        public IDbContextFactory<InventoryDbContext> Factory { get; }

        public static async Task<Fixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            var options = new DbContextOptionsBuilder<InventoryDbContext>().UseSqlite(connection).Options;
            var fixture = new Fixture(connection, new TestContextFactory(options));
            await using var context = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await context.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            return fixture;
        }

        public ValueTask DisposeAsync() => _connection.DisposeAsync();
    }

    private sealed class TestContextFactory(DbContextOptions<InventoryDbContext> options)
        : IDbContextFactory<InventoryDbContext>
    {
        public InventoryDbContext CreateDbContext() => new(options);

        public Task<InventoryDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new InventoryDbContext(options));
        }
    }
}
