using System.Text.Json;
using EShop.Contracts.Events;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Payment.Infrastructure.Authorization;
using Payment.Infrastructure.Data;
using Payment.Infrastructure.Data.Entities;
using Payment.Infrastructure.Options;

namespace Payment.Infrastructure.IntegrationTests;

public sealed class PaymentRequestReceiptPersistenceTests
{
    [Fact]
    public async Task PaymentRequestReceipt_PersistsAndReloadsRequestAndExactResult()
    {
        await using var fixture = await Fixture.CreateAsync();
        var eventId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var paymentAttemptId = Guid.NewGuid();
        var receivedAtUtc = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
        var occurredAtUtc = receivedAtUtc.AddMinutes(-1);
        var processedAtUtc = receivedAtUtc.AddSeconds(2);
        const string resultType = "PaymentAuthorizationSucceededIntegrationEvent";
        const string resultPayload = "{\"eventId\":\"same-event\",\"authorizedAmount\":125.25}";
        const string resultRoutingKey = "payment.authorization.succeeded";

        await using (var context = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            var receipt = new PaymentRequestReceipt(eventId, orderId, paymentAttemptId, 125.25m, "inr",
                occurredAtUtc, 1, receivedAtUtc);
            receipt.StoreResult(resultType, resultPayload, resultRoutingKey, processedAtUtc);
            context.PaymentRequestReceipts.Add(receipt);
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var loaded = await verify.PaymentRequestReceipts.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(eventId, loaded.EventId);
        Assert.Equal(orderId, loaded.OrderId);
        Assert.Equal(paymentAttemptId, loaded.PaymentAttemptId);
        Assert.Equal(125.25m, loaded.Amount);
        Assert.Equal("INR", loaded.Currency);
        Assert.Equal(occurredAtUtc, loaded.OccurredAtUtc);
        Assert.Equal(1, loaded.SchemaVersion);
        Assert.Equal(PaymentRequestProcessingStatus.Processed, loaded.ProcessingStatus);
        Assert.Equal(resultType, loaded.ResultEventType);
        Assert.Equal(resultPayload, loaded.ResultPayload);
        Assert.Equal(resultRoutingKey, loaded.ResultRoutingKey);
        Assert.Equal(receivedAtUtc, loaded.ReceivedAtUtc);
        Assert.Equal(processedAtUtc, loaded.ProcessedAtUtc);
        Assert.Equal(TimeSpan.Zero, loaded.ReceivedAtUtc.Offset);
        Assert.Equal(TimeSpan.Zero, loaded.ProcessedAtUtc!.Value.Offset);
    }

    [Fact]
    public async Task PaymentRequestReceipts_DatabaseRejectsDuplicateEventId()
    {
        await using var fixture = await Fixture.CreateAsync();
        var eventId = Guid.NewGuid();
        var nowUtc = DateTimeOffset.UtcNow;

        await using (var first = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            first.PaymentRequestReceipts.Add(CreateReceipt(eventId, nowUtc));
            await first.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var duplicate = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        duplicate.PaymentRequestReceipts.Add(CreateReceipt(eventId, nowUtc));
        await Assert.ThrowsAsync<DbUpdateException>(() => duplicate.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void PaymentRequestReceipt_RejectsInvalidData()
    {
        var nowUtc = DateTimeOffset.UtcNow;
        Assert.Throws<ArgumentException>(() => new PaymentRequestReceipt(
            Guid.Empty, Guid.NewGuid(), Guid.NewGuid(), 10m, "USD", nowUtc, 1, nowUtc));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PaymentRequestReceipt(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 0m, "USD", nowUtc, 1, nowUtc));
        Assert.Throws<ArgumentException>(() => new PaymentRequestReceipt(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 10m, "US", nowUtc, 1, nowUtc));
        Assert.Throws<ArgumentException>(() => new PaymentRequestReceipt(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 10m, "USD", nowUtc, 1,
            nowUtc.ToOffset(TimeSpan.FromHours(1))));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PaymentRequestReceipt(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 10m, "USD", nowUtc, 0, nowUtc));
    }

    [Fact]
    public void PaymentRequestReceipt_RejectsResultBeforeReceiptAndDuplicateResult()
    {
        var receivedAtUtc = DateTimeOffset.UtcNow;
        var receipt = CreateReceipt(Guid.NewGuid(), receivedAtUtc);

        Assert.Throws<ArgumentOutOfRangeException>(() => receipt.StoreResult(
            "Succeeded", "{}", "payment.authorization.succeeded", receivedAtUtc.AddSeconds(-1)));
        receipt.StoreResult("Succeeded", "{}", "payment.authorization.succeeded", receivedAtUtc);
        Assert.Throws<InvalidOperationException>(() => receipt.StoreResult(
            "Succeeded", "{}", "payment.authorization.succeeded", receivedAtUtc.AddSeconds(1)));
    }

    [Fact]
    public async Task PaymentAuthorizationProcessor_AuthorizesByDefaultAndPersistsExactResult()
    {
        await using var fixture = await ProcessorFixture.CreateAsync();
        var request = CreateRequest();

        var result = await fixture.Processor.ProcessAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(nameof(PaymentAuthorizationSucceededIntegrationEvent), result.EventType);
        Assert.Equal("payment.authorization.succeeded", result.RoutingKey);
        var contract = JsonSerializer.Deserialize<PaymentAuthorizationSucceededIntegrationEvent>(result.Payload,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(contract);
        Assert.Equal(request.OrderId, contract.OrderId);
        Assert.Equal(request.PaymentAttemptId, contract.PaymentAttemptId);
        Assert.Equal(request.Amount, contract.AuthorizedAmount);
        Assert.Equal(request.Currency, contract.Currency);

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var receipt = await verify.PaymentRequestReceipts.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(result.EventType, receipt.ResultEventType);
        Assert.Equal(result.Payload, receipt.ResultPayload);
        Assert.Equal(result.RoutingKey, receipt.ResultRoutingKey);
        Assert.Equal(PaymentRequestProcessingStatus.Processed, receipt.ProcessingStatus);
    }

    [Fact]
    public async Task PaymentAuthorizationProcessor_DeclinesWhenConfigured()
    {
        await using var fixture = await ProcessorFixture.CreateAsync(new PaymentSimulationOptions
        {
            DeclinePayments = true,
            FailureCode = "SIMULATED_DECLINE",
            FailureReason = "Test decline."
        });

        var result = await fixture.Processor.ProcessAsync(CreateRequest(), TestContext.Current.CancellationToken);

        Assert.Equal(nameof(PaymentAuthorizationFailedIntegrationEvent), result.EventType);
        Assert.Equal("payment.authorization.failed", result.RoutingKey);
        var contract = JsonSerializer.Deserialize<PaymentAuthorizationFailedIntegrationEvent>(result.Payload,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(contract);
        Assert.Equal("SIMULATED_DECLINE", contract.FailureCode);
        Assert.Equal("Test decline.", contract.FailureReason);
    }

    [Fact]
    public async Task PaymentAuthorizationProcessor_DuplicateReusesStoredResult()
    {
        await using var fixture = await ProcessorFixture.CreateAsync();
        var request = CreateRequest();

        var first = await fixture.Processor.ProcessAsync(request, TestContext.Current.CancellationToken);
        var duplicate = await fixture.Processor.ProcessAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(first, duplicate);
        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, await verify.PaymentRequestReceipts.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task PaymentAuthorizationProcessor_RejectsDuplicateEventIdWithDifferentDetails()
    {
        await using var fixture = await ProcessorFixture.CreateAsync();
        var request = CreateRequest();
        await fixture.Processor.ProcessAsync(request, TestContext.Current.CancellationToken);
        var conflictingRequest = new PaymentAuthorizationRequestedIntegrationEvent(
            request.EventId,
            request.OrderId,
            request.PaymentAttemptId,
            request.Amount + 1m,
            request.Currency,
            request.OccurredAtUtc);

        await Assert.ThrowsAsync<InvalidPaymentRequestDuplicateException>(() =>
            fixture.Processor.ProcessAsync(conflictingRequest, TestContext.Current.CancellationToken));
        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, await verify.PaymentRequestReceipts.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task PaymentAuthorizationProcessor_RejectsDuplicateEventIdWithDifferentOccurredAtUtc()
    {
        await using var fixture = await ProcessorFixture.CreateAsync();
        var request = CreateRequest();
        await fixture.Processor.ProcessAsync(request, TestContext.Current.CancellationToken);
        var conflictingRequest = new PaymentAuthorizationRequestedIntegrationEvent(
            request.EventId,
            request.OrderId,
            request.PaymentAttemptId,
            request.Amount,
            request.Currency,
            request.OccurredAtUtc.AddSeconds(1),
            request.SchemaVersion);

        await Assert.ThrowsAsync<InvalidPaymentRequestDuplicateException>(() =>
            fixture.Processor.ProcessAsync(conflictingRequest, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task PaymentAuthorizationProcessor_RejectsDuplicateEventIdWithDifferentSchemaVersion()
    {
        await using var fixture = await ProcessorFixture.CreateAsync();
        var request = CreateRequest();
        await fixture.Processor.ProcessAsync(request, TestContext.Current.CancellationToken);
        var conflictingRequest = new PaymentAuthorizationRequestedIntegrationEvent(
            request.EventId,
            request.OrderId,
            request.PaymentAttemptId,
            request.Amount,
            request.Currency,
            request.OccurredAtUtc,
            request.SchemaVersion + 1);

        await Assert.ThrowsAsync<InvalidPaymentRequestDuplicateException>(() =>
            fixture.Processor.ProcessAsync(conflictingRequest, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task PaymentAuthorizationProcessor_ConcurrentDuplicatesShareOneStoredResult()
    {
        await using var fixture = await ProcessorFixture.CreateAsync();
        var request = CreateRequest();

        var results = await Task.WhenAll(
            fixture.Processor.ProcessAsync(request, TestContext.Current.CancellationToken),
            fixture.Processor.ProcessAsync(request, TestContext.Current.CancellationToken));

        Assert.Equal(results[0], results[1]);
        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, await verify.PaymentRequestReceipts.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task PaymentAuthorizationProcessor_PersistenceFailureDoesNotReturnResultOrLeaveReceipt()
    {
        await using var fixture = await ProcessorFixture.CreateAsync();
        await using (var setup = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            await setup.Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER FailPaymentReceiptUpdate BEFORE UPDATE ON PaymentRequestReceipts BEGIN SELECT RAISE(ABORT, 'forced payment receipt persistence failure'); END;",
                TestContext.Current.CancellationToken);
        }

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            fixture.Processor.ProcessAsync(CreateRequest(), TestContext.Current.CancellationToken));

        await using var verify = await fixture.Factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Empty(await verify.PaymentRequestReceipts.ToListAsync(TestContext.Current.CancellationToken));
    }

    private static PaymentRequestReceipt CreateReceipt(Guid eventId, DateTimeOffset nowUtc) =>
        new(eventId, Guid.NewGuid(), Guid.NewGuid(), 10m, "USD", nowUtc, 1, nowUtc);

    private static PaymentAuthorizationRequestedIntegrationEvent CreateRequest() => new(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 125.25m, "USD", DateTimeOffset.UtcNow);

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;

        private Fixture(SqliteConnection connection, IDbContextFactory<PaymentDbContext> factory)
        {
            _connection = connection;
            Factory = factory;
        }

        public IDbContextFactory<PaymentDbContext> Factory { get; }

        public static async Task<Fixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            var options = new DbContextOptionsBuilder<PaymentDbContext>().UseSqlite(connection).Options;
            var factory = new TestContextFactory(options);
            await using (var context = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await context.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            return new Fixture(connection, factory);
        }

        public ValueTask DisposeAsync() => _connection.DisposeAsync();
    }

    private sealed class ProcessorFixture : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;

        private ProcessorFixture(
            SqliteConnection connection,
            IDbContextFactory<PaymentDbContext> factory,
            IPaymentAuthorizationProcessor processor)
        {
            _connection = connection;
            Factory = factory;
            Processor = processor;
        }

        public IDbContextFactory<PaymentDbContext> Factory { get; }

        public IPaymentAuthorizationProcessor Processor { get; }

        public static async Task<ProcessorFixture> CreateAsync(PaymentSimulationOptions? simulation = null)
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            var options = new DbContextOptionsBuilder<PaymentDbContext>().UseSqlite(connection).Options;
            var factory = new TestContextFactory(options);
            await using (var context = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await context.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            var processor = new PaymentAuthorizationProcessor(
                factory,
                Microsoft.Extensions.Options.Options.Create(simulation ?? new PaymentSimulationOptions()),
                Microsoft.Extensions.Options.Options.Create(new PaymentRoutingOptions()));
            return new ProcessorFixture(connection, factory, processor);
        }

        public ValueTask DisposeAsync() => _connection.DisposeAsync();
    }

    private sealed class TestContextFactory(DbContextOptions<PaymentDbContext> options)
        : IDbContextFactory<PaymentDbContext>
    {
        public PaymentDbContext CreateDbContext() => new(options);

        public Task<PaymentDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new PaymentDbContext(options));
        }
    }
}
