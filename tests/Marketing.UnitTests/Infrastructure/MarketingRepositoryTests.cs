using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Marketing.Domain.Entities;
using Marketing.Domain.Enums;
using Marketing.Infrastructure.Data;
using Marketing.Infrastructure.Exceptions;
using Marketing.Infrastructure.Repositories;
using Xunit;

namespace Marketing.UnitTests.Infrastructure;

public sealed class MarketingRepositoryTests
{
    [Fact]
    public async Task CampaignRepository_PersistsCampaignAndLoadsDiscounts()
    {
        await using var connection = await CreateConnectionAsync();
        var options = CreateOptions(connection);
        var campaign = CreateCampaign();
        campaign.AddDiscount(new Discount(campaign.Id, DiscountType.Percentage, 20m, 50m, 25m));
        campaign.AddDiscount(new Discount(campaign.Id, DiscountType.FixedAmount, 5m, isActive: false));
        campaign.Activate(DateTime.UtcNow);

        await using (var writeContext = new MarketingDbContext(options))
        {
            await writeContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            await new CampaignRepository(writeContext).AddAsync(campaign, TestContext.Current.CancellationToken);
        }

        await using var readContext = new MarketingDbContext(options);
        var repository = new CampaignRepository(readContext);
        var loaded = await repository.GetByIdAsync(campaign.Id, TestContext.Current.CancellationToken);
        var all = await repository.GetAllAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal(CampaignStatus.Active, loaded.Status);
        Assert.Equal(DateTimeKind.Utc, loaded.StartDateUtc.Kind);
        Assert.Equal(DateTimeKind.Utc, loaded.EndDateUtc.Kind);
        Assert.Equal(2, loaded.Discounts.Count);
        Assert.Equal(2, Assert.Single(all).Discounts.Count);
        Assert.All(loaded.Discounts, discount => Assert.Equal(loaded.Id, discount.CampaignId));
    }

    [Fact]
    public async Task CampaignRepository_UpdatePersistsDomainStateChanges()
    {
        await using var connection = await CreateConnectionAsync();
        var options = CreateOptions(connection);
        var campaign = CreateCampaign();
        campaign.Activate(DateTime.UtcNow);
        await using (var context = new MarketingDbContext(options))
        {
            await context.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            await new CampaignRepository(context).AddAsync(campaign, TestContext.Current.CancellationToken);
        }

        await using (var updateContext = new MarketingDbContext(options))
        {
            var repository = new CampaignRepository(updateContext);
            var loaded = await repository.GetByIdAsync(campaign.Id, TestContext.Current.CancellationToken);
            Assert.NotNull(loaded);
            loaded.Deactivate();
            await repository.UpdateAsync(loaded, TestContext.Current.CancellationToken);
        }

        await using var readContext = new MarketingDbContext(options);
        var updated = await new CampaignRepository(readContext)
            .GetByIdAsync(campaign.Id, TestContext.Current.CancellationToken);
        Assert.Equal(CampaignStatus.Inactive, updated!.Status);
    }

    [Fact]
    public async Task CouponRepository_PersistsAndLooksUpNormalizedCode()
    {
        await using var connection = await CreateConnectionAsync();
        var options = CreateOptions(connection);
        var campaign = CreateCampaign();
        var coupon = new Coupon(" spring-20 ", campaign.Id, DateTime.UtcNow.AddDays(1), 4);
        await using (var context = new MarketingDbContext(options))
        {
            await context.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            await new CampaignRepository(context).AddAsync(campaign, TestContext.Current.CancellationToken);
            await new CouponRepository(context).AddAsync(coupon, TestContext.Current.CancellationToken);
        }

        await using var readContext = new MarketingDbContext(options);
        var repository = new CouponRepository(readContext);
        var loaded = await repository.GetByCodeAsync(" spring-20 ", TestContext.Current.CancellationToken);
        var byId = await repository.GetByIdAsync(coupon.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(loaded);
        Assert.Equal("SPRING-20", loaded.Code);
        Assert.Equal(0, loaded.CurrentUsageCount);
        Assert.Equal(coupon.Id, byId!.Id);
    }

    [Fact]
    public async Task CouponRepository_EnforcesUniqueCouponCodes()
    {
        await using var connection = await CreateConnectionAsync();
        var options = CreateOptions(connection);
        var campaign = CreateCampaign();
        await using var context = new MarketingDbContext(options);
        await context.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        await new CampaignRepository(context).AddAsync(campaign, TestContext.Current.CancellationToken);
        var repository = new CouponRepository(context);
        await repository.AddAsync(new Coupon("same-code", campaign.Id, DateTime.UtcNow.AddDays(1), 2),
            TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<DbUpdateException>(() => repository.AddAsync(
            new Coupon("SAME-CODE", campaign.Id, DateTime.UtcNow.AddDays(1), 2),
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CouponRepository_UpdatePersistsActiveStateWithoutChangingUsage()
    {
        await using var connection = await CreateConnectionAsync();
        var options = CreateOptions(connection);
        var campaign = CreateCampaign();
        var coupon = new Coupon("change-state", campaign.Id, DateTime.UtcNow.AddDays(1), 3);
        await using (var setupContext = new MarketingDbContext(options))
        {
            await setupContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            await new CampaignRepository(setupContext).AddAsync(campaign, TestContext.Current.CancellationToken);
            await new CouponRepository(setupContext).AddAsync(coupon, TestContext.Current.CancellationToken);
        }

        await using (var updateContext = new MarketingDbContext(options))
        {
            var repository = new CouponRepository(updateContext);
            var loaded = await repository.GetByIdAsync(coupon.Id, TestContext.Current.CancellationToken);
            Assert.NotNull(loaded);
            loaded.Deactivate();
            await repository.UpdateAsync(loaded, TestContext.Current.CancellationToken);
        }

        await using var readContext = new MarketingDbContext(options);
        var updated = await new CouponRepository(readContext)
            .GetByIdAsync(coupon.Id, TestContext.Current.CancellationToken);
        Assert.False(updated!.IsActive);
        Assert.Equal(0, updated.CurrentUsageCount);
    }

    [Fact]
    public async Task CouponRepository_ConcurrentUsageUpdatesCannotExceedMaximum()
    {
        await using var connection = await CreateConnectionAsync();
        var options = CreateOptions(connection);
        var campaign = CreateCampaign();
        campaign.Activate(DateTime.UtcNow);
        var coupon = new Coupon("one-use", campaign.Id, DateTime.UtcNow.AddDays(1), 1);
        await using (var setupContext = new MarketingDbContext(options))
        {
            await setupContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            await new CampaignRepository(setupContext).AddAsync(campaign, TestContext.Current.CancellationToken);
            await new CouponRepository(setupContext).AddAsync(coupon, TestContext.Current.CancellationToken);
        }

        await using var firstContext = new MarketingDbContext(options);
        await using var secondContext = new MarketingDbContext(options);
        var firstRepository = new CouponRepository(firstContext);
        var secondRepository = new CouponRepository(secondContext);
        var firstCoupon = await firstRepository.GetByIdAsync(coupon.Id, TestContext.Current.CancellationToken);
        var secondCoupon = await secondRepository.GetByIdAsync(coupon.Id, TestContext.Current.CancellationToken);
        var now = DateTime.UtcNow;
        Assert.NotNull(firstCoupon);
        Assert.NotNull(secondCoupon);
        firstCoupon.RegisterUsage(campaign, now);
        secondCoupon.RegisterUsage(campaign, now);

        await firstRepository.UpdateAsync(firstCoupon, TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<CouponUsageConcurrencyException>(() =>
            secondRepository.UpdateAsync(secondCoupon, TestContext.Current.CancellationToken));

        await using var verifyContext = new MarketingDbContext(options);
        var storedCoupon = await new CouponRepository(verifyContext)
            .GetByIdAsync(coupon.Id, TestContext.Current.CancellationToken);
        Assert.Equal(1, storedCoupon!.CurrentUsageCount);
    }

    [Fact]
    public async Task RepositoryReads_PropagateCancellationToken()
    {
        await using var connection = await CreateConnectionAsync();
        var options = CreateOptions(connection);
        await using var context = new MarketingDbContext(options);
        await context.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new CampaignRepository(context).GetAllAsync(cancellation.Token));
    }

    private static Campaign CreateCampaign()
    {
        var now = DateTime.UtcNow;
        return Campaign.Create("Sale", "Test campaign", now.AddMinutes(-1), now.AddHours(1));
    }

    private static async Task<SqliteConnection> CreateConnectionAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        return connection;
    }

    private static DbContextOptions<MarketingDbContext> CreateOptions(SqliteConnection connection) =>
        new DbContextOptionsBuilder<MarketingDbContext>()
            .UseSqlite(connection)
            .Options;
}
