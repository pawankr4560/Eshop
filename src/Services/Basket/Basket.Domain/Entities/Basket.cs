namespace Basket.Domain.Entities;

public sealed class Basket
{
    private readonly List<BasketItem> _items = [];
    private readonly IReadOnlyCollection<BasketItem> _readOnlyItems;

    public string CustomerId { get; }

    public IReadOnlyCollection<BasketItem> Items => _readOnlyItems;

    public Basket(string customerId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(customerId);

        CustomerId = customerId;
        _readOnlyItems = _items.AsReadOnly();
    }

    public void AddItem(int productId, string productName, decimal unitPrice, int quantity)
    {
        var item = new BasketItem(productId, productName, unitPrice, quantity);
        var existingItem = _items.SingleOrDefault(existing => existing.ProductId == productId);

        if (existingItem is null)
        {
            _items.Add(item);
            return;
        }

        var updatedQuantity = checked(existingItem.Quantity + item.Quantity);
        existingItem.UpdateDetails(item.ProductName, item.UnitPrice, updatedQuantity);
    }

    public void UpdateItemQuantity(int productId, int quantity)
    {
        if (productId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(productId), "Product ID must be positive.");
        }

        var item = _items.SingleOrDefault(existing => existing.ProductId == productId);
        if (item is null)
        {
            throw new KeyNotFoundException($"Product '{productId}' is not in the basket.");
        }

        item.SetQuantity(quantity);
    }

    public bool RemoveItem(int productId)
    {
        if (productId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(productId), "Product ID must be positive.");
        }

        var item = _items.SingleOrDefault(existing => existing.ProductId == productId);
        return item is not null && _items.Remove(item);
    }

    public void Clear() => _items.Clear();
}
