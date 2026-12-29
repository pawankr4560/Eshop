using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Notification.Infrastructure.Data;
using Notification.Infrastructure.Idempotency;

namespace Notification.Infrastructure.IntegrationTests;

public sealed class ProcessedIntegrationEventExecutorTests
{
    [Fact]
    public async Task ExecuteOnceAsync_PersistsReceiptAfterProcessingSucceeds()
    {
        await using var fixture = await Fixture.CreateAsync();
        var eventId = Guid.NewGuid();
        var processCount = 0;

        var result = await fixture.Executor.ExecuteOnceAsync(eventId, _ =>
        {
            processCount++;
            return Task.CompletedTask;
        }, TestContext.Current.CancellationToken);

        Assert.Equal(EventExecutionResult.Processed, result);
        Assert.Equal(1, processCount);
        await using var context = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var receipt = await context.ProcessedIntegrationEvents.SingleAsync(TestContext.Current.CancellationToken);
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
            _ => Task.FromException(new InvalidOperationException("controlled failure")),
            TestContext.Current.CancellationToken));

        await using (var context = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            Assert.False(await context.ProcessedIntegrationEvents.AnyAsync(TestContext.Current.CancellationToken));
        }

        var retryResult = await fixture.Executor.ExecuteOnceAsync(
            eventId, _ => Task.CompletedTask, TestContext.Current.CancellationToken);
        Assert.Equal(EventExecutionResult.Processed, retryResult);
    }

    [Fact]
    public async Task ExecuteOnceAsync_IndependentEventIdsProcessNormally()
    {
        await using var fixture = await Fixture.CreateAsync();
        var processCount = 0;

        var first = await fixture.Executor.ExecuteOnceAsync(Guid.NewGuid(), _ => { processCount++; return Task.CompletedTask; }, TestContext.Current.CancellationToken);
        var second = await fixture.Executor.ExecuteOnceAsync(Guid.NewGuid(), _ => { processCount++; return Task.CompletedTask; }, TestContext.Current.CancellationToken);

        Assert.Equal(EventExecutionResult.Processed, first);
        Assert.Equal(EventExecutionResult.Processed, second);
        Assert.Equal(2, processCount);
        await using var context = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, await context.ProcessedIntegrationEvents.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ExecuteOnceAsync_DatabaseFailurePropagates()
    {
        var failure = new IOException("database unavailable");
        var executor = new ProcessedIntegrationEventExecutor(new FailingContextFactory(failure));

        var propagated = await Assert.ThrowsAsync<IOException>(() => executor.ExecuteOnceAsync(
            Guid.NewGuid(), _ => Task.CompletedTask, TestContext.Current.CancellationToken));

        Assert.Same(failure, propagated);
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;

        private Fixture(SqliteConnection connection, IDbContextFactory<NotificationDbContext> factory)
        {
            _connection = connection;
            Factory = factory;
            Executor = new ProcessedIntegrationEventExecutor(factory);
        }

        public IDbContextFactory<NotificationDbContext> Factory { get; }
        public ProcessedIntegrationEventExecutor Executor { get; }

        public static async Task<Fixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            var options = new DbContextOptionsBuilder<NotificationDbContext>().UseSqlite(connection).Options;
            var factory = new TestContextFactory(options);
            await using (var context = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await context.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            return new Fixture(connection, factory);
        }

        public ValueTask DisposeAsync() => _connection.DisposeAsync();
    }

    private sealed class TestContextFactory(DbContextOptions<NotificationDbContext> options)
        : IDbContextFactory<NotificationDbContext>
    {
        public NotificationDbContext CreateDbContext() => new(options);
        public Task<NotificationDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new NotificationDbContext(options));
    }

    private sealed class FailingContextFactory(Exception failure) : IDbContextFactory<NotificationDbContext>
    {
        public NotificationDbContext CreateDbContext() => throw failure;
        public Task<NotificationDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromException<NotificationDbContext>(failure);
    }
}
