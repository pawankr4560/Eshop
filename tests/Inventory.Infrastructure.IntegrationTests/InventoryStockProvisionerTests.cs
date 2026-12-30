using Inventory.Domain.Entities;
using Inventory.Infrastructure.Data;
using Inventory.StockProvisioning;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.IntegrationTests;

public sealed class InventoryStockProvisionerTests
{
    [Fact]
    public void CommandParser_RequiresSupportedOperationAndPositiveIntegers()
    {
        Assert.False(InventoryStockProvisioningCommandParser.TryParse(
            ["delete", "12", "4"], out _, out var operationError));
        Assert.Contains("create' or 'add-stock", operationError);

        Assert.False(InventoryStockProvisioningCommandParser.TryParse(
            ["create", "0", "4"], out _, out var productIdError));
        Assert.Contains("ProductId", productIdError);

        Assert.False(InventoryStockProvisioningCommandParser.TryParse(
            ["add-stock", "12", "-1"], out _, out var quantityError));
        Assert.Contains("Quantity", quantityError);

        Assert.True(InventoryStockProvisioningCommandParser.TryParse(
            ["create", "12", "4"], out var command, out _));
        Assert.Equal(new InventoryStockProvisioningCommand(InventoryStockProvisioningOperation.Create, 12, 4), command);
    }

    [Fact]
    public async Task Create_PersistsOpeningQuantity()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await Fixture.CreateAsync(cancellationToken);
        var provisioner = new InventoryStockProvisioner(fixture.Factory);

        var result = await provisioner.ExecuteAsync(new InventoryStockProvisioningCommand(
            InventoryStockProvisioningOperation.Create,
            ProductId: 71,
            Quantity: 13), cancellationToken);

        Assert.Equal(InventoryStockProvisioningStatus.Created, result.Status);
        Assert.Equal(13, result.AvailableQuantity);
        await using var verify = await fixture.Factory.CreateDbContextAsync(cancellationToken);
        var item = await verify.InventoryItems.SingleAsync(value => value.ProductId == 71, cancellationToken);
        Assert.Equal(13, item.AvailableQuantity);
        Assert.Equal(0, item.ReservedQuantity);
        Assert.Equal(0, item.Version);
    }

    [Fact]
    public async Task Create_ExistingProductRefusesWithoutChangingStock()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await Fixture.CreateAsync(cancellationToken);
        await fixture.SeedAsync(72, 9, cancellationToken);
        var provisioner = new InventoryStockProvisioner(fixture.Factory);

        var result = await provisioner.ExecuteAsync(new InventoryStockProvisioningCommand(
            InventoryStockProvisioningOperation.Create,
            ProductId: 72,
            Quantity: 100), cancellationToken);

        Assert.Equal(InventoryStockProvisioningStatus.AlreadyExists, result.Status);
        await using var verify = await fixture.Factory.CreateDbContextAsync(cancellationToken);
        var item = await verify.InventoryItems.SingleAsync(value => value.ProductId == 72, cancellationToken);
        Assert.Equal(9, item.AvailableQuantity);
        Assert.Equal(0, item.Version);
    }

    [Fact]
    public async Task AddStock_UpdatesExistingProductAndPersistsQuantity()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await Fixture.CreateAsync(cancellationToken);
        await fixture.SeedAsync(73, 8, cancellationToken);
        var provisioner = new InventoryStockProvisioner(fixture.Factory);

        var result = await provisioner.ExecuteAsync(new InventoryStockProvisioningCommand(
            InventoryStockProvisioningOperation.AddStock,
            ProductId: 73,
            Quantity: 5), cancellationToken);

        Assert.Equal(InventoryStockProvisioningStatus.StockAdded, result.Status);
        Assert.Equal(13, result.AvailableQuantity);
        await using var verify = await fixture.Factory.CreateDbContextAsync(cancellationToken);
        var item = await verify.InventoryItems.SingleAsync(value => value.ProductId == 73, cancellationToken);
        Assert.Equal(13, item.AvailableQuantity);
        Assert.Equal(1, item.Version);
    }

    [Fact]
    public async Task AddStock_UnknownProductDoesNotCreateInventoryItem()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await Fixture.CreateAsync(cancellationToken);
        var provisioner = new InventoryStockProvisioner(fixture.Factory);

        var result = await provisioner.ExecuteAsync(new InventoryStockProvisioningCommand(
            InventoryStockProvisioningOperation.AddStock,
            ProductId: 74,
            Quantity: 5), cancellationToken);

        Assert.Equal(InventoryStockProvisioningStatus.ProductNotFound, result.Status);
        await using var verify = await fixture.Factory.CreateDbContextAsync(cancellationToken);
        Assert.Empty(await verify.InventoryItems.ToListAsync(cancellationToken));
    }

    private sealed class Fixture(SqliteConnection connection, SqliteInventoryDbContextFactory factory) : IAsyncDisposable
    {
        public SqliteInventoryDbContextFactory Factory { get; } = factory;

        public static async Task<Fixture> CreateAsync(CancellationToken cancellationToken)
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync(cancellationToken);
            var factory = new SqliteInventoryDbContextFactory(connection);
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            await db.Database.EnsureCreatedAsync(cancellationToken);
            return new Fixture(connection, factory);
        }

        public async Task SeedAsync(int productId, int quantity, CancellationToken cancellationToken)
        {
            await using var db = await Factory.CreateDbContextAsync(cancellationToken);
            db.InventoryItems.Add(InventoryItem.Create(productId, quantity, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync(cancellationToken);
        }

        public ValueTask DisposeAsync() => connection.DisposeAsync();
    }

    private sealed class SqliteInventoryDbContextFactory(SqliteConnection connection) : IDbContextFactory<InventoryDbContext>
    {
        private readonly DbContextOptions<InventoryDbContext> _options = new DbContextOptionsBuilder<InventoryDbContext>()
            .UseSqlite(connection)
            .Options;

        public InventoryDbContext CreateDbContext() => new(_options);

        public Task<InventoryDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(CreateDbContext());
        }
    }
}
