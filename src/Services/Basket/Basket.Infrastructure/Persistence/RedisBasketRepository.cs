using System.Text.Json;
using Basket.Application.Interfaces;
using Basket.Infrastructure.Options;
using Basket.Infrastructure.Persistence.Models;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using BasketEntity = Basket.Domain.Entities.Basket;

namespace Basket.Infrastructure.Persistence;

public sealed class RedisBasketRepository : IBasketRepository
{
    private const string CacheKeyPrefix = "basket:";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IDistributedCache _cache;
    private readonly TimeSpan _basketExpiration;

    public RedisBasketRepository(IDistributedCache cache, IOptions<RedisOptions> options)
    {
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentNullException.ThrowIfNull(options);

        _cache = cache;
        _basketExpiration = options.Value.BasketExpiration;
        if (_basketExpiration <= TimeSpan.Zero || _basketExpiration > TimeSpan.FromDays(365))
        {
            throw new InvalidOperationException(
                "Basket expiration must be greater than zero and no more than 365 days.");
        }
    }

    public async Task<BasketEntity?> GetByCustomerIdAsync(
        string customerId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(customerId);

        var json = await _cache.GetStringAsync(GetKey(customerId), cancellationToken);
        if (json is null)
        {
            return null;
        }

        var document = JsonSerializer.Deserialize<BasketCacheDocument>(json, JsonOptions)
            ?? throw new InvalidDataException("The cached basket document is empty or invalid.");

        if (!string.Equals(document.CustomerId, customerId, StringComparison.Ordinal))
        {
            throw new InvalidDataException("The cached basket customer does not match its cache key.");
        }

        var basket = new BasketEntity(customerId);
        foreach (var item in document.Items)
        {
            basket.AddItem(item.ProductId, item.ProductName, item.UnitPrice, item.Quantity);
        }

        return basket;
    }

    public async Task SaveAsync(BasketEntity basket, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(basket);

        var document = new BasketCacheDocument
        {
            CustomerId = basket.CustomerId,
            Items = basket.Items
                .Select(item => new BasketCacheItem
                {
                    ProductId = item.ProductId,
                    ProductName = item.ProductName,
                    UnitPrice = item.UnitPrice,
                    Quantity = item.Quantity
                })
                .ToList()
        };

        var json = JsonSerializer.Serialize(document, JsonOptions);
        await _cache.SetStringAsync(
            GetKey(basket.CustomerId),
            json,
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = _basketExpiration },
            cancellationToken);
    }

    public Task DeleteAsync(string customerId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(customerId);
        return _cache.RemoveAsync(GetKey(customerId), cancellationToken);
    }

    private static string GetKey(string customerId) => $"{CacheKeyPrefix}{customerId}";
}
