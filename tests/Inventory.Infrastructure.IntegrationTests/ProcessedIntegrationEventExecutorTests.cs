using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Idempotency;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.IntegrationTests;

public sealed class ProcessedIntegrationEventExecutorTests
{
    [Fact]
    public async Task ExecuteOnceAsync_NewEventProcessesAndPersistsReceipt()
    {
        await using var fixture = await Fixture.CreateAsync();
        var eventId = Guid.NewGuid();
        var processCount = 0;

        var result = await fixture.Executor.ExecuteOnceAsync(
            eventId,
            _ =>
            {
                processCount++;
                return Task.CompletedTask;
            },
            TestContext.Current.CancellationToken);

        Assert.Equal(EventExecutionResult.Processed, result);
        Assert.Equal(1, processCount);
        await using var verifyContext = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var receipt = await verifyContext.ProcessedIntegrationEvents.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(eventId, receipt.EventId);
        Assert.Equal(TimeSpan.Zero, receipt.ProcessedAtUtc.Offset);
    }

    [Fact]
    public async Task ExecuteOnceAsync_ProcessingFailureRollsBackReceiptAndAllowsRetry()
    {
        await using var fixture = await Fixture.CreateAsync();
        var eventId = Guid.NewGuid();

        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Executor.ExecuteOnceAsync(
            eventId,
            _ => Task.FromException(new InvalidOperationException("simulated")),
            TestContext.Current.CancellationToken));

        await using (var verifyContext = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            Assert.False(await verifyContext.ProcessedIntegrationEvents.AnyAsync(TestContext.Current.CancellationToken));
        }

        var result = await fixture.Executor.ExecuteOnceAsync(
            eventId, _ => Task.CompletedTask, TestContext.Current.CancellationToken);
        Assert.Equal(EventExecutionResult.Processed, result);
    }

    [Fact]
    public async Task ProcessedIntegrationEvents_EventIdIsUnique()
    {
        await using var fixture = await Fixture.CreateAsync();
        var eventId = Guid.NewGuid();

        await using (var context = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            context.ProcessedIntegrationEvents.Add(new(eventId));
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var secondContext = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        secondContext.ProcessedIntegrationEvents.Add(new(eventId));
        await Assert.ThrowsAsync<DbUpdateException>(() => secondContext.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;

        private Fixture(SqliteConnection connection, IDbContextFactory<InventoryDbContext> factory)
        {
            _connection = connection;
            Factory = factory;
            Executor = new ProcessedIntegrationEventExecutor(factory);
        }

        public IDbContextFactory<InventoryDbContext> Factory { get; }

        public ProcessedIntegrationEventExecutor Executor { get; }

        public static async Task<Fixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<InventoryDbContext>().UseSqlite(connection).Options;
            var factory = new TestDbContextFactory(options);
            await using (var context = await factory.CreateDbContextAsync())
            {
                await context.Database.EnsureCreatedAsync();
            }

            return new Fixture(connection, factory);
        }

        public ValueTask DisposeAsync() => _connection.DisposeAsync();
    }

    private sealed class TestDbContextFactory(DbContextOptions<InventoryDbContext> options)
        : IDbContextFactory<InventoryDbContext>
    {
        public InventoryDbContext CreateDbContext() => new(options);

        public Task<InventoryDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new InventoryDbContext(options));
    }
}
