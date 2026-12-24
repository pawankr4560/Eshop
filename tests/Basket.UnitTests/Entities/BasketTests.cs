using Basket.Domain.Entities;
using Xunit;

namespace Basket.UnitTests.Entities;

public sealed class BasketTests
{
    [Fact]
    public void AddItem_AddsNewItemWithLineTotal()
    {
        var basket = new Basket.Domain.Entities.Basket("customer-123");

        basket.AddItem(7, "Coffee", 3.25m, 2);

        var item = Assert.Single(basket.Items);
        Assert.Equal(7, item.ProductId);
        Assert.Equal("Coffee", item.ProductName);
        Assert.Equal(3.25m, item.UnitPrice);
        Assert.Equal(2, item.Quantity);
        Assert.Equal(6.50m, item.LineTotal);
    }

    [Fact]
    public void AddItem_WhenProductAlreadyExists_IncrementsQuantityWithoutDuplicate()
    {
        var basket = new Basket.Domain.Entities.Basket("customer-123");
        basket.AddItem(7, "Coffee", 3.25m, 2);

        basket.AddItem(7, "Coffee", 3.25m, 3);

        var item = Assert.Single(basket.Items);
        Assert.Equal(5, item.Quantity);
        Assert.Equal(16.25m, item.LineTotal);
    }

    [Fact]
    public void AddItem_WhenExistingProductDetailsChange_UpdatesItemAndIncrementsQuantity()
    {
        var basket = CreateBasketWithItem();
        var existingItem = Assert.Single(basket.Items);

        basket.AddItem(7, "Fresh Coffee", 4.50m, 3);

        var updatedItem = Assert.Single(basket.Items);
        Assert.Same(existingItem, updatedItem);
        Assert.Equal("Fresh Coffee", updatedItem.ProductName);
        Assert.Equal(4.50m, updatedItem.UnitPrice);
        Assert.Equal(5, updatedItem.Quantity);
        Assert.Equal(22.50m, updatedItem.LineTotal);
    }

    [Fact]
    public void AddItem_WithInvalidUpdatedDetails_DoesNotPartiallyModifyExistingItem()
    {
        var basket = CreateBasketWithItem();
        var existingItem = Assert.Single(basket.Items);

        Assert.Throws<ArgumentException>(() => basket.AddItem(7, "   ", 4.50m, 3));

        var item = Assert.Single(basket.Items);
        Assert.Same(existingItem, item);
        Assert.Equal("Coffee", item.ProductName);
        Assert.Equal(3.25m, item.UnitPrice);
        Assert.Equal(2, item.Quantity);
    }

    [Fact]
    public void UpdateItemQuantity_UpdatesExistingItem()
    {
        var basket = CreateBasketWithItem();

        basket.UpdateItemQuantity(7, 4);

        var item = Assert.Single(basket.Items);
        Assert.Equal(4, item.Quantity);
        Assert.Equal(13m, item.LineTotal);
    }

    [Fact]
    public void RemoveItem_RemovesMatchingProductAndReturnsTrue()
    {
        var basket = CreateBasketWithItem();

        var removed = basket.RemoveItem(7);

        Assert.True(removed);
        Assert.Empty(basket.Items);
    }

    [Fact]
    public void RemoveItem_WhenProductIsMissingReturnsFalse()
    {
        var basket = new Basket.Domain.Entities.Basket("customer-123");

        Assert.False(basket.RemoveItem(7));
    }

    [Fact]
    public void Clear_RemovesAllItems()
    {
        var basket = CreateBasketWithItem();
        basket.AddItem(8, "Tea", 2m, 1);

        basket.Clear();

        Assert.Empty(basket.Items);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_RejectsMissingCustomerId(string? customerId)
    {
        Assert.ThrowsAny<ArgumentException>(() => new Basket.Domain.Entities.Basket(customerId!));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AddItem_RejectsInvalidProductId(int productId)
    {
        var basket = new Basket.Domain.Entities.Basket("customer-123");

        Assert.Throws<ArgumentOutOfRangeException>(() => basket.AddItem(productId, "Coffee", 1m, 1));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AddItem_RejectsBlankProductName(string? productName)
    {
        var basket = new Basket.Domain.Entities.Basket("customer-123");

        Assert.ThrowsAny<ArgumentException>(() => basket.AddItem(7, productName!, 1m, 1));
    }

    [Fact]
    public void AddItem_RejectsNegativeUnitPrice()
    {
        var basket = new Basket.Domain.Entities.Basket("customer-123");

        Assert.Throws<ArgumentOutOfRangeException>(() => basket.AddItem(7, "Coffee", -1m, 1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AddItem_RejectsNonPositiveQuantity(int quantity)
    {
        var basket = new Basket.Domain.Entities.Basket("customer-123");

        Assert.Throws<ArgumentOutOfRangeException>(() => basket.AddItem(7, "Coffee", 1m, quantity));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    public void UpdateItemQuantity_RejectsNonPositiveQuantity(int quantity)
    {
        var basket = CreateBasketWithItem();

        Assert.Throws<ArgumentOutOfRangeException>(() => basket.UpdateItemQuantity(7, quantity));
    }

    [Fact]
    public void UpdateItemQuantity_RejectsMissingProduct()
    {
        var basket = new Basket.Domain.Entities.Basket("customer-123");

        Assert.Throws<KeyNotFoundException>(() => basket.UpdateItemQuantity(7, 2));
    }

    [Fact]
    public void Items_DoesNotExposeMutableCollection()
    {
        var basket = CreateBasketWithItem();
        var collection = Assert.IsAssignableFrom<ICollection<BasketItem>>(basket.Items);

        Assert.True(collection.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => collection.Clear());
    }

    private static Basket.Domain.Entities.Basket CreateBasketWithItem()
    {
        var basket = new Basket.Domain.Entities.Basket("customer-123");
        basket.AddItem(7, "Coffee", 3.25m, 2);
        return basket;
    }
}
