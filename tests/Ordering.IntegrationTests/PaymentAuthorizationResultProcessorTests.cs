using System.Text.Json;
using EShop.Contracts.Events;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Ordering.Domain.Entities;
using Ordering.Domain.Enums;
using Ordering.Domain.ValueObjects;
using Ordering.Infrastructure.Data;
using Ordering.Infrastructure.Data.Entities;
using Ordering.Infrastructure.Messaging;
using Xunit;

namespace Ordering.IntegrationTests;

public sealed class PaymentAuthorizationResultProcessorTests
{
    private static readonly Guid ReservationId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid PaymentAttemptId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    [Fact]
    public async Task PaymentSuccess_ConfirmsOrderAndCompletesSaga()
    {
        await using var fixture = await Fixture.CreateAsync();
        var (order, _) = await SeedAwaitingPaymentAsync(fixture);
        var result = Success(order);

        Assert.Equal(SagaResultProcessingOutcome.Applied,
            await fixture.Processor.ProcessAsync(result, TestContext.Current.CancellationToken));

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var savedOrder = await verify.Orders.SingleAsync(TestContext.Current.CancellationToken);
        var savedSaga = await verify.OrderSagas.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(OrderStatus.Confirmed, savedOrder.OrderStatus);
        Assert.Equal(PaymentStatus.Paid, savedOrder.PaymentStatus);
        Assert.Equal(OrderSagaState.Completed, savedSaga.State);
        Assert.Contains(await verify.ProcessedSagaEvents.ToListAsync(TestContext.Current.CancellationToken),
            receipt => receipt.EventId == result.EventId);
    }

    [Fact]
    public async Task PaymentFailure_FailsPaymentCancelsOrderAndStagesInventoryRelease()
    {
        await using var fixture = await Fixture.CreateAsync();
        var (order, _) = await SeedAwaitingPaymentAsync(fixture);
        var result = Failure(order);

        Assert.Equal(SagaResultProcessingOutcome.Applied,
            await fixture.Processor.ProcessAsync(result, TestContext.Current.CancellationToken));

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var savedOrder = await verify.Orders.SingleAsync(TestContext.Current.CancellationToken);
        var savedSaga = await verify.OrderSagas.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(OrderStatus.Cancelled, savedOrder.OrderStatus);
        Assert.Equal(PaymentStatus.Failed, savedOrder.PaymentStatus);
        Assert.Equal(OrderSagaState.CompensatingInventory, savedSaga.State);
        var outbox = await verify.OutboxMessages.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(typeof(InventoryReleaseRequestedIntegrationEvent).FullName, outbox.EventType);
        var release = JsonSerializer.Deserialize<InventoryReleaseRequestedIntegrationEvent>(outbox.Payload,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(release);
        Assert.Equal(order.OrderId, release.OrderId);
        Assert.Equal(ReservationId, release.ReservationId);
        Assert.Contains("DECLINED", release.Reason);
        Assert.Contains("simulated decline", release.Reason);
    }

    [Fact]
    public async Task DuplicatePaymentSuccess_DoesNotRepeatStateChanges()
    {
        await using var fixture = await Fixture.CreateAsync();
        var (order, _) = await SeedAwaitingPaymentAsync(fixture);
        var result = Success(order);

        Assert.Equal(SagaResultProcessingOutcome.Applied,
            await fixture.Processor.ProcessAsync(result, TestContext.Current.CancellationToken));
        Assert.Equal(SagaResultProcessingOutcome.AlreadyProcessed,
            await fixture.Processor.ProcessAsync(result, TestContext.Current.CancellationToken));

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Single(await verify.ProcessedSagaEvents.ToListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(OrderSagaState.Completed, (await verify.OrderSagas.SingleAsync(TestContext.Current.CancellationToken)).State);
    }

    [Fact]
    public async Task DuplicatePaymentFailure_DoesNotStageAnotherInventoryRelease()
    {
        await using var fixture = await Fixture.CreateAsync();
        var (order, _) = await SeedAwaitingPaymentAsync(fixture);
        var result = Failure(order);

        Assert.Equal(SagaResultProcessingOutcome.Applied,
            await fixture.Processor.ProcessAsync(result, TestContext.Current.CancellationToken));
        Assert.Equal(SagaResultProcessingOutcome.AlreadyProcessed,
            await fixture.Processor.ProcessAsync(result, TestContext.Current.CancellationToken));

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Single(await verify.ProcessedSagaEvents.ToListAsync(TestContext.Current.CancellationToken));
        Assert.Single(await verify.OutboxMessages.ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task PaymentAttemptMismatch_RejectsResultAndRollsBackReceipt()
    {
        await using var fixture = await Fixture.CreateAsync();
        var (order, _) = await SeedAwaitingPaymentAsync(fixture);
        var result = new PaymentAuthorizationSucceededIntegrationEvent(
            Guid.NewGuid(), order.OrderId, Guid.NewGuid(), order.TotalAmount, order.Currency, DateTimeOffset.UtcNow);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            fixture.Processor.ProcessAsync(result, TestContext.Current.CancellationToken));

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Empty(await verify.ProcessedSagaEvents.ToListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(OrderSagaState.AwaitingPayment, (await verify.OrderSagas.SingleAsync(TestContext.Current.CancellationToken)).State);
    }

    [Fact]
    public async Task AuthorizedAmountMismatch_RejectsResultAndRollsBackReceipt()
    {
        await using var fixture = await Fixture.CreateAsync();
        var (order, _) = await SeedAwaitingPaymentAsync(fixture);
        var result = new PaymentAuthorizationSucceededIntegrationEvent(
            Guid.NewGuid(), order.OrderId, PaymentAttemptId, order.TotalAmount + 0.01m, order.Currency, DateTimeOffset.UtcNow);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            fixture.Processor.ProcessAsync(result, TestContext.Current.CancellationToken));

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Empty(await verify.ProcessedSagaEvents.ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AuthorizedCurrencyMismatch_RejectsResultAndRollsBackReceipt()
    {
        await using var fixture = await Fixture.CreateAsync();
        var (order, _) = await SeedAwaitingPaymentAsync(fixture);
        var result = new PaymentAuthorizationSucceededIntegrationEvent(
            Guid.NewGuid(), order.OrderId, PaymentAttemptId, order.TotalAmount, "USD", DateTimeOffset.UtcNow);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            fixture.Processor.ProcessAsync(result, TestContext.Current.CancellationToken));

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Empty(await verify.ProcessedSagaEvents.ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task UnknownOrderId_RejectsResultAndRollsBackReceipt()
    {
        await using var fixture = await Fixture.CreateAsync();
        var result = new PaymentAuthorizationSucceededIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), PaymentAttemptId, 6.50m, "INR", DateTimeOffset.UtcNow);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            fixture.Processor.ProcessAsync(result, TestContext.Current.CancellationToken));

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Empty(await verify.ProcessedSagaEvents.ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReceiptPersistenceFailure_RollsBackPaymentStateChanges()
    {
        await using var fixture = await Fixture.CreateAsync();
        var (order, _) = await SeedAwaitingPaymentAsync(fixture);
        await using (var setup = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            await setup.Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER FailPaymentResultReceipt BEFORE INSERT ON ProcessedSagaEvents BEGIN SELECT RAISE(ABORT, 'forced receipt failure'); END;",
                TestContext.Current.CancellationToken);
        }

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            fixture.Processor.ProcessAsync(Success(order), TestContext.Current.CancellationToken));

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Empty(await verify.ProcessedSagaEvents.ToListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(OrderStatus.Pending, (await verify.Orders.SingleAsync(TestContext.Current.CancellationToken)).OrderStatus);
        Assert.Equal(PaymentStatus.Pending, (await verify.Orders.SingleAsync(TestContext.Current.CancellationToken)).PaymentStatus);
        Assert.Equal(OrderSagaState.AwaitingPayment, (await verify.OrderSagas.SingleAsync(TestContext.Current.CancellationToken)).State);
    }

    [Fact]
    public async Task OutboxPersistenceFailure_RollsBackReceiptOrderAndSagaChanges()
    {
        await using var fixture = await Fixture.CreateAsync();
        var (order, _) = await SeedAwaitingPaymentAsync(fixture);
        await using (var setup = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            await setup.Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER FailInventoryReleaseOutbox BEFORE INSERT ON OutboxMessages BEGIN SELECT RAISE(ABORT, 'forced release outbox failure'); END;",
                TestContext.Current.CancellationToken);
        }

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            fixture.Processor.ProcessAsync(Failure(order), TestContext.Current.CancellationToken));

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Empty(await verify.ProcessedSagaEvents.ToListAsync(TestContext.Current.CancellationToken));
        Assert.Empty(await verify.OutboxMessages.ToListAsync(TestContext.Current.CancellationToken));
        var savedOrder = await verify.Orders.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(OrderStatus.Pending, savedOrder.OrderStatus);
        Assert.Equal(PaymentStatus.Pending, savedOrder.PaymentStatus);
        Assert.Equal(OrderSagaState.AwaitingPayment, (await verify.OrderSagas.SingleAsync(TestContext.Current.CancellationToken)).State);
    }

    [Fact]
    public async Task LatePaymentResult_IsRecordedWithoutOverwritingCompletedSagaOrOrder()
    {
        await using var fixture = await Fixture.CreateAsync();
        var (order, _) = await SeedAwaitingPaymentAsync(fixture);
        await using (var setup = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            var saga = await setup.OrderSagas.SingleAsync(TestContext.Current.CancellationToken);
            var savedOrder = await setup.Orders.SingleAsync(TestContext.Current.CancellationToken);
            saga.RecordPaymentAuthorizationSucceeded(PaymentAttemptId, DateTimeOffset.UtcNow);
            saga.RecordOrderConfirmed(DateTimeOffset.UtcNow);
            savedOrder.MarkPaymentAsPaid();
            savedOrder.Confirm();
            await setup.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        var result = Success(order);

        Assert.Equal(SagaResultProcessingOutcome.IgnoredLate,
            await fixture.Processor.ProcessAsync(result, TestContext.Current.CancellationToken));

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var savedSaga = await verify.OrderSagas.SingleAsync(TestContext.Current.CancellationToken);
        var savedOrderAfter = await verify.Orders.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(OrderSagaState.Completed, savedSaga.State);
        Assert.Equal(OrderStatus.Confirmed, savedOrderAfter.OrderStatus);
        Assert.Equal(PaymentStatus.Paid, savedOrderAfter.PaymentStatus);
        Assert.Single(await verify.ProcessedSagaEvents.ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ConcurrentDuplicatePaymentResults_ApplyOnceAndReturnAlreadyProcessed()
    {
        await using var fixture = await Fixture.CreateAsync();
        var (order, _) = await SeedAwaitingPaymentAsync(fixture);
        var result = Success(order);

        var outcomes = await Task.WhenAll(
            fixture.Processor.ProcessAsync(result, TestContext.Current.CancellationToken),
            fixture.Processor.ProcessAsync(result, TestContext.Current.CancellationToken));

        Assert.Equal(1, outcomes.Count(outcome => outcome == SagaResultProcessingOutcome.Applied));
        Assert.Equal(1, outcomes.Count(outcome => outcome == SagaResultProcessingOutcome.AlreadyProcessed));
        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Single(await verify.ProcessedSagaEvents.ToListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(OrderSagaState.Completed, (await verify.OrderSagas.SingleAsync(TestContext.Current.CancellationToken)).State);
    }

    private static async Task<(Order Order, OrderSaga Saga)> SeedAwaitingPaymentAsync(Fixture fixture)
    {
        var order = CreateOrder();
        var saga = OrderSaga.Start(order.OrderId, ReservationId, PaymentAttemptId, DateTimeOffset.UtcNow);
        saga.RecordInventoryReservationSucceeded(ReservationId, DateTimeOffset.UtcNow);
        await using var db = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        db.Orders.Add(order);
        db.OrderSagas.Add(saga);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return (order, saga);
    }

    private static Order CreateOrder() => Order.Create(
        "customer-1",
        new Address("Customer One", "123 Main Street", "City", "State", "India", "560001"),
        [new OrderItem(7, "Coffee", 3.25m, 2)],
        "INR");

    private static PaymentAuthorizationSucceededIntegrationEvent Success(Order order) => new(
        Guid.NewGuid(), order.OrderId, PaymentAttemptId, order.TotalAmount, order.Currency, DateTimeOffset.UtcNow);

    private static PaymentAuthorizationFailedIntegrationEvent Failure(Order order) => new(
        Guid.NewGuid(), order.OrderId, PaymentAttemptId, "DECLINED", "simulated decline", DateTimeOffset.UtcNow);

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;

        private Fixture(SqliteConnection connection, IDbContextFactory<OrderingDbContext> factory)
        {
            _connection = connection;
            Factory = factory;
            Processor = new PaymentAuthorizationResultProcessor(factory);
        }

        public IDbContextFactory<OrderingDbContext> Factory { get; }

        public PaymentAuthorizationResultProcessor Processor { get; }

        public static async Task<Fixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            var options = new DbContextOptionsBuilder<OrderingDbContext>().UseSqlite(connection).Options;
            var factory = new TestContextFactory(options);
            var fixture = new Fixture(connection, factory);
            await using var db = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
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
