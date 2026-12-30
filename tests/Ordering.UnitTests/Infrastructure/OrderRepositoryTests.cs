using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Ordering.Domain.Entities;
using Ordering.Domain.Enums;
using Ordering.Domain.ValueObjects;
using Ordering.Infrastructure.Data;
using Ordering.Infrastructure.Repositories;
using Xunit;

namespace Ordering.UnitTests.Infrastructure;

public sealed class OrderRepositoryTests
{
    [Fact]
    public async Task AddAndGetById_PersistsOrderItemsAddressAndStatuses()
    {
        await using var connection = await CreateConnectionAsync();
        var options = CreateOptions(connection);
        var expected = CreateOrder("customer-1");

        await using (var writeContext = new OrderingDbContext(options))
        {
            await writeContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            var repository = new OrderRepository(writeContext);
            await repository.AddAsync(expected, TestContext.Current.CancellationToken);
            await repository.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var readContext = new OrderingDbContext(options);
        var loaded = await new OrderRepository(readContext).GetByIdAsync(expected.OrderId, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(expected.OrderId, loaded.OrderId);
        Assert.Equal("customer-1", loaded.CustomerId);
        Assert.Equal("INR", loaded.Currency);
        Assert.Equal(expected.ShippingAddress, loaded.ShippingAddress);
        Assert.Equal(OrderStatus.Pending, loaded.OrderStatus);
        Assert.Equal(PaymentStatus.Pending, loaded.PaymentStatus);
        Assert.Equal(6.5m, loaded.TotalAmount);
        Assert.Equal("Coffee", Assert.Single(loaded.Items).ProductName);
    }

    [Fact]
    public async Task GetByCustomerId_ReturnsOnlyMatchingOrders()
    {
        await using var connection = await CreateConnectionAsync();
        var options = CreateOptions(connection);
        await using (var context = new OrderingDbContext(options))
        {
            await context.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            var repository = new OrderRepository(context);
            await repository.AddAsync(CreateOrder("customer-1"), TestContext.Current.CancellationToken);
            await repository.AddAsync(CreateOrder("customer-2"), TestContext.Current.CancellationToken);
            await repository.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var readContext = new OrderingDbContext(options);
        var orders = await new OrderRepository(readContext)
            .GetByCustomerIdAsync("customer-2", TestContext.Current.CancellationToken);

        Assert.Equal("customer-2", Assert.Single(orders).CustomerId);
    }

    [Fact]
    public async Task GetById_LoadsTrackedOrderForDomainChanges()
    {
        await using var connection = await CreateConnectionAsync();
        var options = CreateOptions(connection);
        var order = CreateOrder("customer-1");
        await using (var setupContext = new OrderingDbContext(options))
        {
            await setupContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            setupContext.Orders.Add(order);
            await setupContext.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var updateContext = new OrderingDbContext(options))
        {
            var repository = new OrderRepository(updateContext);
            var loaded = await repository.GetByIdAsync(order.OrderId, TestContext.Current.CancellationToken);
            Assert.NotNull(loaded);
            loaded.Cancel();
            await repository.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var verifyContext = new OrderingDbContext(options);
        var updated = await new OrderRepository(verifyContext)
            .GetByIdAsync(order.OrderId, TestContext.Current.CancellationToken);
        Assert.Equal(OrderStatus.Cancelled, updated!.OrderStatus);
    }

    [Fact]
    public async Task RepositoryQueries_PropagateCancellationToken()
    {
        await using var connection = await CreateConnectionAsync();
        var options = CreateOptions(connection);
        await using var context = new OrderingDbContext(options);
        await context.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new OrderRepository(context).GetByCustomerIdAsync("customer-1", cancellation.Token));
    }

    private static async Task<SqliteConnection> CreateConnectionAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        return connection;
    }

    private static DbContextOptions<OrderingDbContext> CreateOptions(SqliteConnection connection) =>
        new DbContextOptionsBuilder<OrderingDbContext>()
            .UseSqlite(connection)
            .Options;

    private static Order CreateOrder(string customerId) => Order.Create(
        customerId,
        new Address("Customer", "123 Main Street", "City", "State", "Country", "12345"),
        [new OrderItem(7, "Coffee", 3.25m, 2)], "INR");
}
