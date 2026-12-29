using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Ordering.Domain.Entities;
using Ordering.Domain.ValueObjects;
using Ordering.Infrastructure.Data;
using Xunit;

namespace Ordering.IntegrationTests;

public sealed class OrderSagaPersistenceTests
{
    private static readonly Guid ReservationId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid PaymentAttemptId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    [Fact]
    public async Task SagaTimestamps_RetainUtcOffsetAfterSaveAndReload()
    {
        await using var fixture = await Fixture.CreateAsync();
        var createdAtUtc = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
        var updatedAtUtc = createdAtUtc.AddMinutes(1);
        var order = CreateOrder();
        var saga = OrderSaga.Start(order.OrderId, ReservationId, PaymentAttemptId, createdAtUtc);
        saga.ScheduleRetry("temporary", updatedAtUtc.AddMinutes(1), updatedAtUtc);

        await using (var save = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            save.Orders.Add(order);
            save.OrderSagas.Add(saga);
            await save.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var reloaded = await verify.OrderSagas.SingleAsync(TestContext.Current.CancellationToken);

        Assert.Equal(TimeSpan.Zero, reloaded.CreatedAtUtc.Offset);
        Assert.Equal(TimeSpan.Zero, reloaded.UpdatedAtUtc.Offset);
        Assert.Equal(TimeSpan.Zero, Assert.IsType<DateTimeOffset>(reloaded.NextAttemptAtUtc).Offset);
        Assert.Equal(createdAtUtc, reloaded.CreatedAtUtc);
        Assert.Equal(updatedAtUtc, reloaded.UpdatedAtUtc);
    }

    [Fact]
    public async Task RecoveredAtUtc_RetainsUtcOffsetAfterSaveAndReload()
    {
        await using var fixture = await Fixture.CreateAsync();
        var order = CreateOrder();
        var createdAtUtc = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
        var saga = OrderSaga.Start(order.OrderId, ReservationId, PaymentAttemptId, createdAtUtc);
        saga.RecordInventoryReservationSucceeded(ReservationId, createdAtUtc.AddMinutes(1));
        saga.RecordPaymentAuthorizationFailed(PaymentAttemptId, "DECLINED", createdAtUtc.AddMinutes(2));
        saga.RecordInventoryReleaseFailed(ReservationId, "TEMPORARY_FAILURE", createdAtUtc.AddMinutes(3));
        var recoveredAtUtc = createdAtUtc.AddMinutes(4);
        saga.RecoverFromNeedsAttention(recoveredAtUtc);

        await using (var save = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            save.Orders.Add(order);
            save.OrderSagas.Add(saga);
            await save.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var reloaded = await verify.OrderSagas.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(recoveredAtUtc, reloaded.RecoveredAtUtc);
        Assert.Equal(TimeSpan.Zero, Assert.IsType<DateTimeOffset>(reloaded.RecoveredAtUtc).Offset);
    }

    [Fact]
    public async Task ConcurrentSagaUpdates_ThrowDbUpdateConcurrencyExceptionForStaleContext()
    {
        await using var fixture = await Fixture.CreateAsync();
        var order = CreateOrder();
        await using (var seed = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            seed.Orders.Add(order);
            seed.OrderSagas.Add(OrderSaga.Start(order.OrderId, ReservationId, PaymentAttemptId, DateTimeOffset.UtcNow));
            await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var first = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        await using var second = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var firstSaga = await first.OrderSagas.SingleAsync(TestContext.Current.CancellationToken);
        var staleSaga = await second.OrderSagas.SingleAsync(TestContext.Current.CancellationToken);

        var now = DateTimeOffset.UtcNow;
        firstSaga.ScheduleRetry("first writer", now.AddMinutes(1), now);
        staleSaga.RequestCancellation(now.AddSeconds(1));

        await first.SaveChangesAsync(TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            second.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    private static Order CreateOrder() => Order.Create(
        "customer-1",
        new Address("Customer One", "123 Main Street", "City", "State", "Country", "12345"),
        [new OrderItem(1, "Coffee", 3m, 1)], "INR");

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;

        private Fixture(SqliteConnection connection, IDbContextFactory<OrderingDbContext> factory)
        {
            _connection = connection;
            Factory = factory;
        }

        public IDbContextFactory<OrderingDbContext> Factory { get; }

        public static async Task<Fixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            var options = new DbContextOptionsBuilder<OrderingDbContext>().UseSqlite(connection).Options;
            var fixture = new Fixture(connection, new TestContextFactory(options));
            await using var context = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await context.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            return fixture;
        }

        public ValueTask DisposeAsync() => _connection.DisposeAsync();
    }

    private sealed class TestContextFactory(DbContextOptions<OrderingDbContext> options)
        : IDbContextFactory<OrderingDbContext>
    {
        public OrderingDbContext CreateDbContext() => new(options);

        public Task<OrderingDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new OrderingDbContext(options));
        }
    }
}
