using System.Collections.Concurrent;
using Basket.Domain.Entities;
using Basket.Infrastructure.Options;
using Basket.Infrastructure.Persistence;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using Xunit;
using BasketEntity = Basket.Domain.Entities.Basket;

namespace Basket.IntegrationTests.Infrastructure;

public sealed class RedisBasketRepositoryTests
{
    [Fact]
    public async Task SaveAsync_AndGetByCustomerIdAsync_RoundTripBasketDataAndExpiration()
    {
        var cache = new TestDistributedCache();
        var expiration = TimeSpan.FromDays(3);
        var repository = CreateRepository(cache, expiration);
        var basket = new BasketEntity("customer-42");
        basket.AddItem(17, "Tea", 2.75m, 3);
        basket.AddItem(24, "Coffee", 5.10m, 1);

        await repository.SaveAsync(basket, TestContext.Current.CancellationToken);
        var restored = await repository.GetByCustomerIdAsync(
            basket.CustomerId,
            TestContext.Current.CancellationToken);

        Assert.NotNull(restored);
        Assert.Equal(basket.CustomerId, restored.CustomerId);
        Assert.Equal(2, restored.Items.Count);
        Assert.Contains(restored.Items, item =>
            item.ProductId == 17 && item.ProductName == "Tea" && item.UnitPrice == 2.75m && item.Quantity == 3);
        Assert.Contains(restored.Items, item =>
            item.ProductId == 24 && item.ProductName == "Coffee" && item.UnitPrice == 5.10m && item.Quantity == 1);
        Assert.Equal(expiration, cache.LastEntryOptions?.AbsoluteExpirationRelativeToNow);
        Assert.True(cache.Contains("basket:customer-42"));
    }

    [Fact]
    public async Task GetByCustomerIdAsync_WhenCacheEntryIsMissing_ReturnsNull()
    {
        var repository = CreateRepository(new TestDistributedCache());

        var basket = await repository.GetByCustomerIdAsync(
            "customer-missing",
            TestContext.Current.CancellationToken);

        Assert.Null(basket);
    }

    [Fact]
    public async Task DeleteAsync_RemovesCustomerBasketEntry()
    {
        var cache = new TestDistributedCache();
        var repository = CreateRepository(cache);
        var basket = new BasketEntity("customer-delete");
        basket.AddItem(17, "Tea", 2.75m, 1);
        await repository.SaveAsync(basket, TestContext.Current.CancellationToken);

        await repository.DeleteAsync(basket.CustomerId, TestContext.Current.CancellationToken);

        Assert.False(cache.Contains("basket:customer-delete"));
        Assert.Null(await repository.GetByCustomerIdAsync(
            basket.CustomerId,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Constructor_RejectsInvalidBasketExpiration()
    {
        var options = Options.Create(new RedisOptions { BasketExpiration = TimeSpan.Zero });

        Assert.Throws<InvalidOperationException>(() =>
            new RedisBasketRepository(new TestDistributedCache(), options));
    }

    private static RedisBasketRepository CreateRepository(
        IDistributedCache cache,
        TimeSpan? expiration = null)
    {
        return new RedisBasketRepository(
            cache,
            Options.Create(new RedisOptions
            {
                Configuration = "test-redis",
                BasketExpiration = expiration ?? TimeSpan.FromDays(7)
            }));
    }

    private sealed class TestDistributedCache : IDistributedCache
    {
        private readonly ConcurrentDictionary<string, byte[]> _entries = new(StringComparer.Ordinal);

        public DistributedCacheEntryOptions? LastEntryOptions { get; private set; }

        public bool Contains(string key) => _entries.ContainsKey(key);

        public byte[]? Get(string key)
        {
            return _entries.TryGetValue(key, out var value) ? value.ToArray() : null;
        }

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult(Get(key));
        }

        public void Refresh(string key)
        {
        }

        public Task RefreshAsync(string key, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        public void Remove(string key) => _entries.TryRemove(key, out _);

        public Task RemoveAsync(string key, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            Remove(key);
            return Task.CompletedTask;
        }

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
        {
            _entries[key] = value.ToArray();
            LastEntryOptions = options;
        }

        public Task SetAsync(
            string key,
            byte[] value,
            DistributedCacheEntryOptions options,
            CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            Set(key, value, options);
            return Task.CompletedTask;
        }
    }
}
