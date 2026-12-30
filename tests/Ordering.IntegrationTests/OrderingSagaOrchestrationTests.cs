using System.Text.Json;
using EShop.Contracts.Events;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Ordering.Application.DTOs;
using Ordering.Application.Interfaces;
using Ordering.Application.Models;
using Ordering.Application.Services;
using Ordering.Domain.Entities;
using Ordering.Domain.Enums;
using Ordering.Domain.ValueObjects;
using Ordering.Infrastructure.Data;
using Ordering.Infrastructure.Messaging;
using Ordering.Infrastructure.Options;
using Ordering.Infrastructure.Repositories;
using Ordering.Infrastructure.Services;
using Xunit;

namespace Ordering.IntegrationTests;

public sealed class OrderingSagaOrchestrationTests
{
    private static readonly Guid ReservationId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid PaymentAttemptId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    [Fact]
    public async Task NewOrder_PersistsConfiguredCurrency()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using (var db = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            var service = new OrderService(new OrderRepository(db), new FixedProductService(), new FixedCurrencyProvider("EUR"));
            await service.CreateOrderAsync("customer-1", new CreateOrderRequest
            {
                ShippingAddress = new AddressRequest
                {
                    FullName = "Customer", AddressLine = "123 Main Street", City = "City", State = "State",
                    Country = "France", PostalCode = "75001"
                },
                Items = [new CreateOrderItemRequest { ProductId = 7, Quantity = 2 }]
            }, TestContext.Current.CancellationToken);
        }

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var order = await verify.Orders.Include(value => value.Items).SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal("EUR", order.Currency);
        Assert.Equal(6.5m, order.TotalAmount);
    }

    [Fact]
    public async Task OrderSagaAndInitialCommands_ArePersistedTogether()
    {
        await using var fixture = await Fixture.CreateAsync();
        var order = CreateOrder();
        var now = DateTimeOffset.UtcNow;
        var saga = OrderSaga.Start(order.OrderId, ReservationId, PaymentAttemptId, now);
        var created = new OrderCreatedIntegrationEvent(Guid.NewGuid(), order.OrderId, order.CustomerId,
            order.TotalAmount, order.Items.Select(item => new OrderItemCreatedIntegrationEvent(item.ProductId, item.Quantity)), now);
        var reservation = ReservationCommand(order.OrderId, now);

        await using (var db = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            await new OrderRepository(db).AddOrderSagaWithOutboxAsync(order, saga, created, reservation, TestContext.Current.CancellationToken);

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, await verify.Orders.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(1, await verify.OrderSagas.CountAsync(TestContext.Current.CancellationToken));
        var outbox = await verify.OutboxMessages.OrderBy(message => message.OccurredAtUtc).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, outbox.Count);
        Assert.Contains(outbox, message => message.Id == created.EventId);
        Assert.Contains(outbox, message => message.Id == reservation.EventId);
    }

    [Fact]
    public async Task OrderAndSagaRollBack_WhenOutboxInsertFails()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using (var db = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            await db.Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER FailOutboxInsert BEFORE INSERT ON OutboxMessages BEGIN SELECT RAISE(ABORT, 'outbox unavailable'); END;",
                TestContext.Current.CancellationToken);
        }

        var order = CreateOrder();
        var now = DateTimeOffset.UtcNow;
        var saga = OrderSaga.Start(order.OrderId, ReservationId, PaymentAttemptId, now);
        var created = new OrderCreatedIntegrationEvent(Guid.NewGuid(), order.OrderId, order.CustomerId,
            order.TotalAmount, order.Items.Select(item => new OrderItemCreatedIntegrationEvent(item.ProductId, item.Quantity)), now);
        await using (var db = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            await Assert.ThrowsAsync<DbUpdateException>(() => new OrderRepository(db).AddOrderSagaWithOutboxAsync(
                order, saga, created, ReservationCommand(order.OrderId, now), TestContext.Current.CancellationToken));

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Empty(await verify.Orders.ToListAsync(TestContext.Current.CancellationToken));
        Assert.Empty(await verify.OrderSagas.ToListAsync(TestContext.Current.CancellationToken));
        Assert.Empty(await verify.OutboxMessages.ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReservationSuccess_TransitionsSagaAndStagesPaymentCommandUsingPersistedAmount()
    {
        await using var fixture = await Fixture.CreateAsync();
        var settings = new OrderingSagaOptions { Currency = "INR" };
        var currencyProvider = new OrderingSagaCurrencyProvider(Options.Create(settings));
        var (order, saga) = await SeedSagaAsync(fixture, currencyProvider.Currency);
        settings.Currency = "USD";
        var result = Success(order.OrderId, ReservationId);

        var outcome = await fixture.Processor().ProcessAsync(result, TestContext.Current.CancellationToken);

        Assert.Equal(SagaResultProcessingOutcome.Applied, outcome);
        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var storedSaga = await verify.OrderSagas.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(OrderSagaState.AwaitingPayment, storedSaga.State);
        var payment = Assert.Single(await verify.OutboxMessages.Where(message => message.EventType == typeof(PaymentAuthorizationRequestedIntegrationEvent).FullName).ToListAsync(TestContext.Current.CancellationToken));
        var paymentEvent = JsonSerializer.Deserialize<PaymentAuthorizationRequestedIntegrationEvent>(payment.Payload, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(paymentEvent);
        Assert.Equal(order.TotalAmount, paymentEvent.Amount);
        Assert.Equal("INR", paymentEvent.Currency);
        Assert.NotEqual(settings.Currency, paymentEvent.Currency);
        Assert.Equal(saga.PaymentAttemptId, paymentEvent.PaymentAttemptId);
        Assert.True(await verify.ProcessedSagaEvents.AnyAsync(receipt => receipt.EventId == result.EventId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReservationFailure_CancelsSagaAndOrder()
    {
        await using var fixture = await Fixture.CreateAsync();
        var (order, _) = await SeedSagaAsync(fixture);
        var result = new InventoryReservationFailedIntegrationEvent(Guid.NewGuid(), order.OrderId, ReservationId,
            "INSUFFICIENT_STOCK", "Unavailable", DateTimeOffset.UtcNow);

        Assert.Equal(SagaResultProcessingOutcome.Applied,
            await fixture.Processor().ProcessAsync(result, TestContext.Current.CancellationToken));
        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Equal(OrderSagaState.Cancelled, (await verify.OrderSagas.SingleAsync(TestContext.Current.CancellationToken)).State);
        Assert.Equal(OrderStatus.Cancelled, (await verify.Orders.SingleAsync(TestContext.Current.CancellationToken)).OrderStatus);
        Assert.Empty(await verify.OutboxMessages.ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RepeatedEventId_IsAcknowledgableDuplicateWithoutSecondTransitionOrCommand()
    {
        await using var fixture = await Fixture.CreateAsync();
        var (order, _) = await SeedSagaAsync(fixture);
        var result = Success(order.OrderId, ReservationId);
        var processor = fixture.Processor();

        Assert.Equal(SagaResultProcessingOutcome.Applied, await processor.ProcessAsync(result, TestContext.Current.CancellationToken));
        Assert.Equal(SagaResultProcessingOutcome.AlreadyProcessed, await processor.ProcessAsync(result, TestContext.Current.CancellationToken));
        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Single(await verify.OutboxMessages.ToListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(1, await verify.ProcessedSagaEvents.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MismatchedReservationId_RollsBackReceiptAndSagaTransition()
    {
        await using var fixture = await Fixture.CreateAsync();
        var (order, _) = await SeedSagaAsync(fixture);
        var result = Success(order.OrderId, Guid.NewGuid());

        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Processor().ProcessAsync(result, TestContext.Current.CancellationToken));
        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Equal(OrderSagaState.AwaitingInventoryReservation, (await verify.OrderSagas.SingleAsync(TestContext.Current.CancellationToken)).State);
        Assert.Empty(await verify.ProcessedSagaEvents.ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ResultForUnknownOrder_RollsBackReceipt()
    {
        await using var fixture = await Fixture.CreateAsync();
        var result = Success(Guid.NewGuid(), ReservationId);
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Processor().ProcessAsync(result, TestContext.Current.CancellationToken));
        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Empty(await verify.ProcessedSagaEvents.ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task LateResult_IsRecordedButDoesNotRepeatTransitionOrPaymentCommand()
    {
        await using var fixture = await Fixture.CreateAsync();
        var (order, _) = await SeedSagaAsync(fixture);
        await using (var db = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            var saga = await db.OrderSagas.SingleAsync(TestContext.Current.CancellationToken);
            saga.RecordInventoryReservationSucceeded(ReservationId, DateTimeOffset.UtcNow);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var late = Success(order.OrderId, ReservationId);
        Assert.Equal(SagaResultProcessingOutcome.IgnoredLate,
            await fixture.Processor().ProcessAsync(late, TestContext.Current.CancellationToken));
        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Equal(OrderSagaState.AwaitingPayment, (await verify.OrderSagas.SingleAsync(TestContext.Current.CancellationToken)).State);
        Assert.Empty(await verify.OutboxMessages.ToListAsync(TestContext.Current.CancellationToken));
        Assert.Single(await verify.ProcessedSagaEvents.ToListAsync(TestContext.Current.CancellationToken));
    }

    private static async Task<(Order Order, OrderSaga Saga)> SeedSagaAsync(Fixture fixture, string currency = "INR")
    {
        var order = CreateOrder(currency);
        var saga = OrderSaga.Start(order.OrderId, ReservationId, PaymentAttemptId, DateTimeOffset.UtcNow);
        await using var db = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        db.Orders.Add(order);
        db.OrderSagas.Add(saga);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return (order, saga);
    }

    private static Order CreateOrder(string currency = "INR") => Order.Create("customer-1",
        new Address("Customer", "123 Main Street", "City", "State", "India", "560001"),
        [new OrderItem(7, "Coffee", 3.25m, 2)], currency);

    private static InventoryReservationRequestedIntegrationEvent ReservationCommand(Guid orderId, DateTimeOffset now) =>
        new(Guid.NewGuid(), orderId, ReservationId, [new InventoryReservationItem(7, 2)], now);

    private static InventoryReservationSucceededIntegrationEvent Success(Guid orderId, Guid reservationId) =>
        new(Guid.NewGuid(), orderId, reservationId, DateTimeOffset.UtcNow);

    private sealed class FixedProductService : IProductService
    {
        public Task<ProductDetails?> GetByIdAsync(int productId, CancellationToken cancellationToken) =>
            Task.FromResult<ProductDetails?>(productId == 7 ? new ProductDetails(7, "Coffee", 3.25m, 10) : null);
    }

    private sealed class FixedCurrencyProvider(string currency) : IOrderCurrencyProvider
    {
        public string Currency => currency;
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;
        private Fixture(SqliteConnection connection, IDbContextFactory<OrderingDbContext> factory) { _connection = connection; Factory = factory; }
        public IDbContextFactory<OrderingDbContext> Factory { get; }
        public InventoryReservationResultProcessor Processor() => new(Factory);

        public static async Task<Fixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            var options = new DbContextOptionsBuilder<OrderingDbContext>().UseSqlite(connection).Options;
            var fixture = new Fixture(connection, new TestContextFactory(options));
            await using var db = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            return fixture;
        }
        public ValueTask DisposeAsync() => _connection.DisposeAsync();
    }

    private sealed class TestContextFactory(DbContextOptions<OrderingDbContext> options) : IDbContextFactory<OrderingDbContext>
    {
        public OrderingDbContext CreateDbContext() => new(options);
        public Task<OrderingDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        { cancellationToken.ThrowIfCancellationRequested(); return Task.FromResult(new OrderingDbContext(options)); }
    }
}
