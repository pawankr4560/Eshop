namespace Basket.Infrastructure.Persistence.Models;

public sealed class BasketCacheDocument
{
    public string CustomerId { get; set; } = string.Empty;

    public List<BasketCacheItem> Items { get; set; } = [];
}
