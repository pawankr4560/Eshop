using System.Text.Json;
using EShop.Contracts.Events;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Ordering.Application.Interfaces;
using Ordering.Domain.Entities;
using Ordering.Domain.ValueObjects;
using Ordering.Infrastructure.Data;
using Ordering.Infrastructure.Data.Entities;
using Ordering.Infrastructure.Messaging;
using Ordering.Infrastructure.Options;
using Ordering.Infrastructure.Repositories;
using RabbitMQ.Client.Exceptions;
using Xunit;

namespace Ordering.IntegrationTests;

public sealed class OutboxPatternTests
{
    [Fact]
    public async Task AddOrderWithOutboxAsync_PersistsOrderAndMessageTogether()
    {
        await using var fixture = await Fixture.CreateAsync();
        var order = CreateOrder();
        var integrationEvent = CreateEvent(order);
        var repository = new OrderRepository(await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken));

        await repository.AddOrderWithOutboxAsync(order, integrationEvent, TestContext.Current.CancellationToken);

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, await verify.Orders.CountAsync(TestContext.Current.CancellationToken));
        var message = await verify.OutboxMessages.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(integrationEvent.EventId, message.Id);
        Assert.Equal(typeof(OrderCreatedIntegrationEvent).FullName, message.EventType);
        using var payload = JsonDocument.Parse(message.Payload);
        Assert.Equal(integrationEvent.EventId, payload.RootElement.GetProperty("eventId").GetGuid());
        Assert.Null(message.ProcessedAtUtc);
    }

    [Fact]
    public async Task AddOrderWithOutboxAsync_RollsBackOrderWhenOutboxInsertFails()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using (var setup = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            await setup.Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER FailOutboxInsert BEFORE INSERT ON OutboxMessages BEGIN SELECT RAISE(ABORT, 'forced outbox insert failure'); END;",
                TestContext.Current.CancellationToken);
        }

        var repository = new OrderRepository(await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<DbUpdateException>(() => repository.AddOrderWithOutboxAsync(
            CreateOrder(), CreateEvent(CreateOrder()), TestContext.Current.CancellationToken));

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, await verify.Orders.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, await verify.OutboxMessages.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ProcessPendingBatchAsync_MarksProcessedOnlyAfterPublisherConfirmation()
    {
        await using var fixture = await Fixture.CreateAsync();
        var integrationEvent = CreateEvent(CreateOrder());
        await fixture.AddOutboxMessageAsync(integrationEvent);
        var publisher = new RecordingPublisher { WaitForConfirmation = true };
        var processor = fixture.CreateProcessor(publisher);

        var processing = processor.ProcessPendingBatchAsync(TestContext.Current.CancellationToken);
        await publisher.PublishStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await using (var duringPublish = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            var message = await duringPublish.OutboxMessages.SingleAsync(TestContext.Current.CancellationToken);
            Assert.Null(message.ProcessedAtUtc);
        }

        publisher.Confirm();
        Assert.Equal(1, await processing);
        await using var afterPublish = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.NotNull((await afterPublish.OutboxMessages.SingleAsync(TestContext.Current.CancellationToken)).ProcessedAtUtc);
    }

    [Fact]
    public async Task ProcessPendingBatchAsync_DispatchesAllSupportedEventTypesAndPreservesStoredPayloads()
    {
        await using var fixture = await Fixture.CreateAsync();
        var order = CreateOrder();
        var orderCreated = CreateEvent(order);
        var reservation = new InventoryReservationRequestedIntegrationEvent(Guid.NewGuid(), order.OrderId, Guid.NewGuid(),
            [new InventoryReservationItem(1, 2)], DateTimeOffset.UtcNow);
        var payment = new PaymentAuthorizationRequestedIntegrationEvent(Guid.NewGuid(), order.OrderId, Guid.NewGuid(),
            order.TotalAmount, order.Currency, DateTimeOffset.UtcNow);
        await fixture.AddOutboxMessageAsync(CreateOutboxMessage(orderCreated));
        await fixture.AddOutboxMessageAsync(CreateOutboxMessage(reservation));
        await fixture.AddOutboxMessageAsync(CreateOutboxMessage(payment));
        var publisher = new RecordingPublisher();

        Assert.Equal(3, await fixture.CreateProcessor(publisher).ProcessPendingBatchAsync(TestContext.Current.CancellationToken));

        Assert.Equal(3, publisher.PublishCount);
        Assert.Contains(publisher.PublishedEvents, value => value is OrderCreatedIntegrationEvent published && published.EventId == orderCreated.EventId);
        Assert.Contains(publisher.PublishedEvents, value => value is InventoryReservationRequestedIntegrationEvent published &&
            published.EventId == reservation.EventId && published.ReservationId == reservation.ReservationId);
        Assert.Contains(publisher.PublishedEvents, value => value is PaymentAuthorizationRequestedIntegrationEvent published &&
            published.EventId == payment.EventId && published.PaymentAttemptId == payment.PaymentAttemptId && published.Amount == payment.Amount);
        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.All(await verify.OutboxMessages.ToListAsync(TestContext.Current.CancellationToken), message => Assert.NotNull(message.ProcessedAtUtc));
    }

    [Fact]
    public async Task ProcessPendingBatchAsync_DispatchesInventoryReleaseRequestedEvent()
    {
        await using var fixture = await Fixture.CreateAsync();
        var release = new InventoryReleaseRequestedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "payment authorization failed", DateTimeOffset.UtcNow);
        await fixture.AddOutboxMessageAsync(new OutboxMessage(
            release.EventId,
            typeof(InventoryReleaseRequestedIntegrationEvent).FullName!,
            JsonSerializer.Serialize(release, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
            release.OccurredAtUtc.UtcDateTime));
        var publisher = new RecordingPublisher();

        Assert.Equal(1, await fixture.CreateProcessor(publisher).ProcessPendingBatchAsync(TestContext.Current.CancellationToken));

        var published = Assert.IsType<InventoryReleaseRequestedIntegrationEvent>(Assert.Single(publisher.PublishedEvents));
        Assert.Equal(release.EventId, published.EventId);
        Assert.Equal(release.OrderId, published.OrderId);
        Assert.Equal(release.ReservationId, published.ReservationId);
        Assert.Equal(release.Reason, published.Reason);
    }

    [Fact]
    public async Task ProcessPendingBatchAsync_UnsupportedTypeAndInvalidPayloadRemainUnprocessedAndRetryable()
    {
        await using var fixture = await Fixture.CreateAsync();
        var unsupportedId = Guid.NewGuid();
        var invalidPayloadId = Guid.NewGuid();
        await fixture.AddOutboxMessageAsync(new OutboxMessage(unsupportedId, "Unknown.IntegrationEvent", "{}", DateTime.UtcNow));
        await fixture.AddOutboxMessageAsync(new OutboxMessage(invalidPayloadId,
            typeof(InventoryReservationRequestedIntegrationEvent).FullName!, "{invalid-json", DateTime.UtcNow));
        var publisher = new RecordingPublisher();

        Assert.Equal(2, await fixture.CreateProcessor(publisher).ProcessPendingBatchAsync(TestContext.Current.CancellationToken));

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var messages = await verify.OutboxMessages.ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, messages.Count);
        Assert.All(messages, message =>
        {
            Assert.Null(message.ProcessedAtUtc);
            Assert.Equal(1, message.RetryCount);
            Assert.NotNull(message.NextAttemptAtUtc);
            Assert.NotNull(message.LastError);
            Assert.Null(message.ClaimToken);
        });
        Assert.Equal(0, publisher.PublishCount);
    }

    [Fact]
    public async Task ProcessPendingBatchAsync_SupportedEventPublishFailureLeavesItRetryable()
    {
        await using var fixture = await Fixture.CreateAsync();
        var reservation = new InventoryReservationRequestedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            [new InventoryReservationItem(1, 1)], DateTimeOffset.UtcNow);
        await fixture.AddOutboxMessageAsync(CreateOutboxMessage(reservation));
        var publisher = new RecordingPublisher { Failure = new IOException("broker unavailable") };

        Assert.Equal(1, await fixture.CreateProcessor(publisher).ProcessPendingBatchAsync(TestContext.Current.CancellationToken));

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var message = await verify.OutboxMessages.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Null(message.ProcessedAtUtc);
        Assert.Equal(1, message.RetryCount);
        Assert.Contains("broker unavailable", message.LastError);
        Assert.NotNull(message.NextAttemptAtUtc);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProcessPendingBatchAsync_ReturnOrNackKeepsOutboxMessageUnprocessedAndRetryable(bool isReturn)
    {
        await using var fixture = await Fixture.CreateAsync();
        var payment = new PaymentAuthorizationRequestedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            15m, "INR", DateTimeOffset.UtcNow);
        await fixture.AddOutboxMessageAsync(CreateOutboxMessage(payment));
        var publisher = new RecordingPublisher
        {
            Failure = new PublishException(123, isReturn, isReturn ? "unroutable" : "broker nack")
        };

        Assert.Equal(1, await fixture.CreateProcessor(publisher).ProcessPendingBatchAsync(TestContext.Current.CancellationToken));

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var message = await verify.OutboxMessages.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Null(message.ProcessedAtUtc);
        Assert.Equal(1, message.RetryCount);
        Assert.Contains(isReturn ? "unroutable" : "broker nack", message.LastError);
        Assert.True(message.NextAttemptAtUtc > DateTime.UtcNow);
        Assert.Null(message.ClaimToken);
        Assert.Null(message.ClaimExpiresAtUtc);
    }

    [Fact]
    public async Task ProcessPendingBatchAsync_FailedPublicationIncrementsRetryAndRespectsNextAttempt()
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.AddOutboxMessageAsync(CreateEvent(CreateOrder()));
        var publisher = new RecordingPublisher { Failure = new IOException("broker unavailable") };
        var processor = fixture.CreateProcessor(publisher);

        Assert.Equal(1, await processor.ProcessPendingBatchAsync(TestContext.Current.CancellationToken));
        await using (var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            var message = await verify.OutboxMessages.SingleAsync(TestContext.Current.CancellationToken);
            Assert.Equal(1, message.RetryCount);
            Assert.Contains("broker unavailable", message.LastError);
            Assert.True(message.NextAttemptAtUtc > DateTime.UtcNow);
            Assert.Null(message.ProcessedAtUtc);
        }

        Assert.Equal(0, await processor.ProcessPendingBatchAsync(TestContext.Current.CancellationToken));
        Assert.Equal(1, publisher.PublishCount);
    }

    [Fact]
    public async Task ProcessPendingBatchAsync_FailedMessageDoesNotBlockFollowingMessages()
    {
        await using var fixture = await Fixture.CreateAsync();
        var first = CreateEvent(CreateOrder());
        var second = CreateEvent(CreateOrder());
        await fixture.AddOutboxMessageAsync(first);
        await fixture.AddOutboxMessageAsync(second);
        var publisher = new RecordingPublisher { FailureForEventId = first.EventId };
        var processor = fixture.CreateProcessor(publisher);

        Assert.Equal(2, await processor.ProcessPendingBatchAsync(TestContext.Current.CancellationToken));

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var messages = await verify.OutboxMessages.OrderBy(message => message.Id).ToArrayAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, messages.Single(message => message.Id == first.EventId).RetryCount);
        Assert.NotNull(messages.Single(message => message.Id == second.EventId).ProcessedAtUtc);
        Assert.Equal(2, publisher.PublishCount);
    }

    [Fact]
    public async Task ProcessPendingBatchAsync_DoesNotPublishAlreadyProcessedMessage()
    {
        await using var fixture = await Fixture.CreateAsync();
        var message = CreateOutboxMessage(CreateEvent(CreateOrder()));
        message.MarkProcessed(DateTime.UtcNow);
        await using (var context = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            context.OutboxMessages.Add(message);
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var publisher = new RecordingPublisher();
        Assert.Equal(0, await fixture.CreateProcessor(publisher).ProcessPendingBatchAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, publisher.PublishCount);
    }

    [Fact]
    public async Task ProcessPendingBatchAsync_TwoInstancesDoNotClaimSameMessageConcurrently()
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.AddOutboxMessageAsync(CreateEvent(CreateOrder()));
        var publisher = new RecordingPublisher { WaitForConfirmation = true };
        var firstInstance = fixture.CreateProcessor(publisher);
        var secondInstance = fixture.CreateProcessor(publisher);

        var firstProcessing = firstInstance.ProcessPendingBatchAsync(TestContext.Current.CancellationToken);
        await publisher.PublishStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        var secondCount = await secondInstance.ProcessPendingBatchAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0, secondCount);
        Assert.Equal(1, publisher.PublishCount);
        publisher.Confirm();
        Assert.Equal(1, await firstProcessing);
    }

    private static Order CreateOrder() => Order.Create(
        "customer-1",
        new Address("Customer One", "123 Main Street", "City", "State", "Country", "12345"),
        [new OrderItem(1, "Coffee", 3m, 2)], "INR");

    private static OrderCreatedIntegrationEvent CreateEvent(Order order) => new(
        Guid.NewGuid(), order.OrderId, order.CustomerId, order.TotalAmount,
        order.Items.Select(item => new OrderItemCreatedIntegrationEvent(item.ProductId, item.Quantity)),
        DateTimeOffset.UtcNow);

    private static OutboxMessage CreateOutboxMessage(OrderCreatedIntegrationEvent integrationEvent) => new(
        integrationEvent.EventId,
        typeof(OrderCreatedIntegrationEvent).FullName!,
        JsonSerializer.Serialize(integrationEvent, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
        integrationEvent.OccurredAtUtc.UtcDateTime);

    private static OutboxMessage CreateOutboxMessage(InventoryReservationRequestedIntegrationEvent integrationEvent) => new(
        integrationEvent.EventId,
        typeof(InventoryReservationRequestedIntegrationEvent).FullName!,
        JsonSerializer.Serialize(integrationEvent, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
        integrationEvent.OccurredAtUtc.UtcDateTime);

    private static OutboxMessage CreateOutboxMessage(PaymentAuthorizationRequestedIntegrationEvent integrationEvent) => new(
        integrationEvent.EventId,
        typeof(PaymentAuthorizationRequestedIntegrationEvent).FullName!,
        JsonSerializer.Serialize(integrationEvent, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
        integrationEvent.OccurredAtUtc.UtcDateTime);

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
            var factory = new TestContextFactory(options);
            await using (var context = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await context.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            return new Fixture(connection, factory);
        }

        public async Task AddOutboxMessageAsync(OrderCreatedIntegrationEvent integrationEvent)
        {
            await using var context = await Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            context.OutboxMessages.Add(CreateOutboxMessage(integrationEvent));
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        public async Task AddOutboxMessageAsync(OutboxMessage message)
        {
            await using var context = await Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            context.OutboxMessages.Add(message);
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        public OutboxMessageProcessor CreateProcessor(RecordingPublisher publisher, int maximumRetryDelaySeconds = 60) => new(
            Factory,
            publisher,
            Options.Create(new OutboxPublisherOptions
            {
                BatchSize = 20,
                InitialRetryDelaySeconds = 5,
                MaximumRetryDelaySeconds = maximumRetryDelaySeconds,
                ClaimLeaseSeconds = 60
            }),
            NullLogger<OutboxMessageProcessor>.Instance);

        public ValueTask DisposeAsync() => _connection.DisposeAsync();
    }

    private sealed class TestContextFactory(DbContextOptions<OrderingDbContext> options)
        : IDbContextFactory<OrderingDbContext>
    {
        public OrderingDbContext CreateDbContext() => new(options);
        public Task<OrderingDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new OrderingDbContext(options));
    }

    private sealed class RecordingPublisher : IIntegrationEventPublisher
    {
        private readonly TaskCompletionSource _confirmation = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool WaitForConfirmation { get; init; }
        public Exception? Failure { get; init; }
        public Guid? FailureForEventId { get; init; }
        public int PublishCount { get; private set; }
        public List<object> PublishedEvents { get; } = [];
        public TaskCompletionSource PublishStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task PublishAsync(OrderCreatedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            return RecordAsync(integrationEvent, integrationEvent.EventId, cancellationToken);
        }

        public Task PublishAsync(InventoryReservationRequestedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            return RecordAsync(integrationEvent, integrationEvent.EventId, cancellationToken);
        }

        public Task PublishAsync(PaymentAuthorizationRequestedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            return RecordAsync(integrationEvent, integrationEvent.EventId, cancellationToken);
        }

        public Task PublishAsync(InventoryReleaseRequestedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            return RecordAsync(integrationEvent, integrationEvent.EventId, cancellationToken);
        }

        private Task RecordAsync(object integrationEvent, Guid eventId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PublishCount++;
            PublishedEvents.Add(integrationEvent);
            PublishStarted.TrySetResult();
            if (Failure is not null) return Task.FromException(Failure);
            if (FailureForEventId == eventId)
                return Task.FromException(new IOException("selected message unavailable"));
            return WaitForConfirmation ? _confirmation.Task : Task.CompletedTask;
        }

        public void Confirm() => _confirmation.TrySetResult();
    }
}
