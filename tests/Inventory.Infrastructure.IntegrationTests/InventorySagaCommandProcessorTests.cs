using EShop.Contracts.Events;
using Inventory.Domain.Entities;
using Inventory.Domain.Enums;
using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Saga;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ReservationContractItem = EShop.Contracts.Events.InventoryReservationItem;

namespace Inventory.Infrastructure.IntegrationTests;

public sealed class InventorySagaCommandProcessorTests
{
    [Fact]
    public async Task ReserveAsync_ReservesMultipleItemsAndPersistsResultWithReceipt()
    {
        await using var fixture = await Fixture.CreateAsync();
        await SeedItemsAsync(fixture, (10, 8), (11, 4));
        var command = ReservationCommand([(10, 3), (11, 2)]);

        var result = await fixture.Processor.ReserveAsync(command, TestContext.Current.CancellationToken);

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Equal(5, (await verify.InventoryItems.SingleAsync(item => item.ProductId == 10, TestContext.Current.CancellationToken)).AvailableQuantity);
        Assert.Equal(3, (await verify.InventoryItems.SingleAsync(item => item.ProductId == 10, TestContext.Current.CancellationToken)).ReservedQuantity);
        Assert.Equal(2, (await verify.InventoryItems.SingleAsync(item => item.ProductId == 11, TestContext.Current.CancellationToken)).AvailableQuantity);
        Assert.Equal(2, (await verify.InventoryReservations.Include(value => value.Items).SingleAsync(TestContext.Current.CancellationToken)).Items.Count);
        var receipt = await verify.ProcessedIntegrationEvents.SingleAsync(value => value.EventId == command.EventId, TestContext.Current.CancellationToken);
        Assert.Equal(result.Payload, receipt.ResultPayload);
        Assert.Contains(nameof(InventoryReservationSucceededIntegrationEvent), receipt.ResultEventType);
    }

    [Fact]
    public async Task ReserveAsync_InsufficientStockDoesNotPartiallyReserve()
    {
        await using var fixture = await Fixture.CreateAsync();
        await SeedItemsAsync(fixture, (20, 10), (21, 1));

        var result = await fixture.Processor.ReserveAsync(ReservationCommand([(20, 5), (21, 2)]), TestContext.Current.CancellationToken);

        Assert.Contains("INSUFFICIENT_STOCK", result.Payload);
        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Equal(10, (await verify.InventoryItems.SingleAsync(item => item.ProductId == 20, TestContext.Current.CancellationToken)).AvailableQuantity);
        Assert.Equal(0, (await verify.InventoryItems.SingleAsync(item => item.ProductId == 20, TestContext.Current.CancellationToken)).ReservedQuantity);
        Assert.Empty(await verify.InventoryReservations.ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReserveAsync_DuplicateEventIdReturnsPersistedResultWithoutRepeatingStockChange()
    {
        await using var fixture = await Fixture.CreateAsync();
        await SeedItemsAsync(fixture, (30, 9));
        var command = ReservationCommand([(30, 4)]);
        var first = await fixture.Processor.ReserveAsync(command, TestContext.Current.CancellationToken);

        var duplicate = await fixture.Processor.ReserveAsync(command, TestContext.Current.CancellationToken);

        Assert.Equal(first, duplicate);
        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var item = await verify.InventoryItems.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(5, item.AvailableQuantity);
        Assert.Equal(4, item.ReservedQuantity);
    }

    [Fact]
    public async Task ReserveAsync_DuplicateReservationAndOrderOperationsAreIdempotentOrConflictSafely()
    {
        await using var fixture = await Fixture.CreateAsync();
        await SeedItemsAsync(fixture, (40, 20), (41, 20));
        var first = ReservationCommand([(40, 3)]);
        await fixture.Processor.ReserveAsync(first, TestContext.Current.CancellationToken);

        var identical = new InventoryReservationRequestedIntegrationEvent(
            Guid.NewGuid(), first.OrderId, first.ReservationId,
            [new ReservationContractItem(40, 3)], DateTimeOffset.UtcNow);
        var identicalResult = await fixture.Processor.ReserveAsync(identical, TestContext.Current.CancellationToken);
        Assert.Contains(nameof(InventoryReservationSucceededIntegrationEvent), identicalResult.EventType);

        var conflictingReservation = new InventoryReservationRequestedIntegrationEvent(
            Guid.NewGuid(), first.OrderId, first.ReservationId,
            [new ReservationContractItem(40, 4)], DateTimeOffset.UtcNow);
        var conflictResult = await fixture.Processor.ReserveAsync(conflictingReservation, TestContext.Current.CancellationToken);
        Assert.Contains("RESERVATION_CONFLICT", conflictResult.Payload);

        var duplicateOrder = new InventoryReservationRequestedIntegrationEvent(
            Guid.NewGuid(), first.OrderId, Guid.NewGuid(),
            [new ReservationContractItem(41, 2)], DateTimeOffset.UtcNow);
        var orderConflict = await fixture.Processor.ReserveAsync(duplicateOrder, TestContext.Current.CancellationToken);
        Assert.Contains("RESERVATION_CONFLICT", orderConflict.Payload);

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Equal(17, (await verify.InventoryItems.SingleAsync(item => item.ProductId == 40, TestContext.Current.CancellationToken)).AvailableQuantity);
        Assert.Equal(20, (await verify.InventoryItems.SingleAsync(item => item.ProductId == 41, TestContext.Current.CancellationToken)).AvailableQuantity);
        Assert.Single(await verify.InventoryReservations.ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReserveAsync_ReservationIdAndOrderIdPointingToDifferentRowsReturnsConflict()
    {
        await using var fixture = await Fixture.CreateAsync();
        await SeedItemsAsync(fixture, (42, 10), (44, 10));
        var first = ReservationCommand([(42, 1)]);
        var second = ReservationCommand([(44, 1)]);
        await fixture.Processor.ReserveAsync(first, TestContext.Current.CancellationToken);
        await fixture.Processor.ReserveAsync(second, TestContext.Current.CancellationToken);

        var crossConflict = new InventoryReservationRequestedIntegrationEvent(
            Guid.NewGuid(), second.OrderId, first.ReservationId,
            [new ReservationContractItem(42, 1)], DateTimeOffset.UtcNow);
        var result = await fixture.Processor.ReserveAsync(crossConflict, TestContext.Current.CancellationToken);

        Assert.Contains("RESERVATION_CONFLICT", result.Payload);
        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, await verify.InventoryReservations.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReleaseAsync_RestoresStockAndDuplicateReleaseDoesNotRestoreTwice()
    {
        await using var fixture = await Fixture.CreateAsync();
        await SeedItemsAsync(fixture, (50, 7));
        var reserve = ReservationCommand([(50, 5)]);
        await fixture.Processor.ReserveAsync(reserve, TestContext.Current.CancellationToken);
        var release = new InventoryReleaseRequestedIntegrationEvent(Guid.NewGuid(), reserve.OrderId, reserve.ReservationId, "test", DateTimeOffset.UtcNow);

        await fixture.Processor.ReleaseAsync(release, TestContext.Current.CancellationToken);
        await fixture.Processor.ReleaseAsync(new InventoryReleaseRequestedIntegrationEvent(
            Guid.NewGuid(), reserve.OrderId, reserve.ReservationId, "duplicate", DateTimeOffset.UtcNow), TestContext.Current.CancellationToken);

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var item = await verify.InventoryItems.SingleAsync(TestContext.Current.CancellationToken);
        var reservation = await verify.InventoryReservations.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(7, item.AvailableQuantity);
        Assert.Equal(0, item.ReservedQuantity);
        Assert.Equal(InventoryReservationStatus.Released, reservation.Status);
    }

    [Fact]
    public async Task ReleaseAsync_UnknownReservationAndMismatchedOrderReturnFailuresWithoutMutation()
    {
        await using var fixture = await Fixture.CreateAsync();
        await SeedItemsAsync(fixture, (60, 9));
        var reserve = ReservationCommand([(60, 2)]);
        await fixture.Processor.ReserveAsync(reserve, TestContext.Current.CancellationToken);

        var unknown = await fixture.Processor.ReleaseAsync(new InventoryReleaseRequestedIntegrationEvent(
            Guid.NewGuid(), reserve.OrderId, Guid.NewGuid(), "test", DateTimeOffset.UtcNow), TestContext.Current.CancellationToken);
        var mismatch = await fixture.Processor.ReleaseAsync(new InventoryReleaseRequestedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), reserve.ReservationId, "test", DateTimeOffset.UtcNow), TestContext.Current.CancellationToken);

        Assert.Contains("RESERVATION_NOT_FOUND", unknown.Payload);
        Assert.Contains("ORDER_MISMATCH", mismatch.Payload);
        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Equal(7, (await verify.InventoryItems.SingleAsync(TestContext.Current.CancellationToken)).AvailableQuantity);
        Assert.Equal(InventoryReservationStatus.Reserved, (await verify.InventoryReservations.SingleAsync(TestContext.Current.CancellationToken)).Status);
    }

    [Fact]
    public async Task ReserveAsync_DatabaseFailureRollsBackReceiptAndStockChanges()
    {
        await using var fixture = await Fixture.CreateAsync();
        await SeedItemsAsync(fixture, (70, 9));
        await using (var setup = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            await setup.Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER FailReservationInsert BEFORE INSERT ON InventoryReservations BEGIN SELECT RAISE(ABORT, 'forced reservation failure'); END;",
                TestContext.Current.CancellationToken);
        }
        var command = ReservationCommand([(70, 3)]);

        await Assert.ThrowsAsync<DbUpdateException>(() => fixture.Processor.ReserveAsync(command, TestContext.Current.CancellationToken));

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Equal(9, (await verify.InventoryItems.SingleAsync(TestContext.Current.CancellationToken)).AvailableQuantity);
        Assert.Equal(0, (await verify.InventoryItems.SingleAsync(TestContext.Current.CancellationToken)).ReservedQuantity);
        Assert.False(await verify.ProcessedIntegrationEvents.AnyAsync(value => value.EventId == command.EventId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ConcurrentReservationAttempts_NeverReserveMoreThanAvailableStock()
    {
        await using var fixture = await Fixture.CreateAsync();
        await SeedItemsAsync(fixture, (80, 5));
        var first = ReservationCommand([(80, 4)]);
        var second = ReservationCommand([(80, 4)]);

        var results = await Task.WhenAll(
            CaptureAsync(() => fixture.Processor.ReserveAsync(first, TestContext.Current.CancellationToken)),
            CaptureAsync(() => fixture.Processor.ReserveAsync(second, TestContext.Current.CancellationToken)));
        foreach (var command in new[] { first, second })
        {
            if (results.Any(result => result.Error is not null))
                await fixture.Processor.ReserveAsync(command, TestContext.Current.CancellationToken);
        }

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var item = await verify.InventoryItems.SingleAsync(TestContext.Current.CancellationToken);
        Assert.InRange(item.ReservedQuantity, 0, 5);
        Assert.Equal(5 - item.ReservedQuantity, item.AvailableQuantity);
        Assert.Equal(1, await verify.InventoryReservations.CountAsync(TestContext.Current.CancellationToken));
    }

    private static async Task<(InventorySagaCommandResult? Result, Exception? Error)> CaptureAsync(Func<Task<InventorySagaCommandResult>> action)
    {
        try { return (await action(), null); }
        catch (Exception exception) { return (null, exception); }
    }

    private static InventoryReservationRequestedIntegrationEvent ReservationCommand((int ProductId, int Quantity)[] items) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            items.Select(item => new ReservationContractItem(item.ProductId, item.Quantity)).ToArray(), DateTimeOffset.UtcNow);

    private static async Task SeedItemsAsync(Fixture fixture, params (int ProductId, int Available)[] products)
    {
        await using var context = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var now = DateTimeOffset.UtcNow;
        context.InventoryItems.AddRange(products.Select(product => InventoryItem.Create(product.ProductId, product.Available, now)));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private sealed class Fixture(SqliteConnection connection, IDbContextFactory<InventoryDbContext> factory) : IAsyncDisposable
    {
        public IDbContextFactory<InventoryDbContext> Factory { get; } = factory;
        public InventorySagaCommandProcessor Processor { get; } = new(factory);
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
        public ValueTask DisposeAsync() => connection.DisposeAsync();
    }

    private sealed class TestContextFactory(DbContextOptions<InventoryDbContext> options) : IDbContextFactory<InventoryDbContext>
    {
        public InventoryDbContext CreateDbContext() => new(options);
        public Task<InventoryDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new InventoryDbContext(options));
        }
    }
}
