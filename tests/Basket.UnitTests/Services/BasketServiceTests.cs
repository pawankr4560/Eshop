using Basket.Application.DTOs;
using Basket.Application.Exceptions;
using Basket.Application.Interfaces;
using Basket.Application.Models;
using Basket.Application.Services;
using BasketEntity = Basket.Domain.Entities.Basket;
using Moq;
using Xunit;

namespace Basket.UnitTests.Services;

public sealed class BasketServiceTests
{
    private const string CustomerId = "customer-123";

    private readonly Mock<IBasketRepository> _basketRepository = new();
    private readonly Mock<IProductService> _productService = new();

    private BasketService CreateService() =>
        new(_basketRepository.Object, _productService.Object);

    [Fact]
    public async Task GetBasketAsync_WhenBasketExists_ReturnsMappedResponse()
    {
        var basket = CreateBasket();
        _basketRepository
            .Setup(repository => repository.GetByCustomerIdAsync(CustomerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(basket);

        var response = await CreateService().GetBasketAsync(CustomerId, TestContext.Current.CancellationToken);

        Assert.Equal(CustomerId, response.CustomerId);
        var item = Assert.Single(response.Items);
        Assert.Equal(7, item.ProductId);
        Assert.Equal("Coffee", item.ProductName);
        Assert.Equal(3.25m, item.UnitPrice);
        Assert.Equal(2, item.Quantity);
        Assert.Equal(6.50m, response.Total);
    }

    [Fact]
    public async Task GetBasketAsync_WhenBasketDoesNotExist_ReturnsEmptyResponse()
    {
        _basketRepository
            .Setup(repository => repository.GetByCustomerIdAsync(CustomerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((BasketEntity?)null);

        var response = await CreateService().GetBasketAsync(CustomerId, TestContext.Current.CancellationToken);

        Assert.Equal(CustomerId, response.CustomerId);
        Assert.Empty(response.Items);
        Assert.Equal(0m, response.Total);
        _basketRepository.Verify(
            repository => repository.SaveAsync(It.IsAny<BasketEntity>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task AddItemAsync_WhenBasketDoesNotExist_CreatesAndSavesBasket()
    {
        SetupProduct();
        _basketRepository
            .Setup(repository => repository.GetByCustomerIdAsync(CustomerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((BasketEntity?)null);
        BasketEntity? savedBasket = null;
        _basketRepository
            .Setup(repository => repository.SaveAsync(It.IsAny<BasketEntity>(), It.IsAny<CancellationToken>()))
            .Callback<BasketEntity, CancellationToken>((basket, _) => savedBasket = basket)
            .Returns(Task.CompletedTask);

        var response = await CreateService().AddItemAsync(
            CustomerId,
            new AddBasketItemRequest { ProductId = 7, Quantity = 2 },
            TestContext.Current.CancellationToken);

        Assert.NotNull(savedBasket);
        Assert.Equal(CustomerId, savedBasket.CustomerId);
        var item = Assert.Single(savedBasket.Items);
        Assert.Equal("Coffee", item.ProductName);
        Assert.Equal(3.25m, item.UnitPrice);
        Assert.Equal(2, item.Quantity);
        Assert.Equal(6.50m, response.Total);
        _productService.Verify(
            service => service.GetByIdAsync(7, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task AddItemAsync_WhenProductAlreadyExists_UsesLatestProductDetails()
    {
        var basket = CreateBasket();
        SetupProduct(name: "Fresh Coffee", price: 4.50m);
        _basketRepository
            .Setup(repository => repository.GetByCustomerIdAsync(CustomerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(basket);
        _basketRepository
            .Setup(repository => repository.SaveAsync(basket, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var response = await CreateService().AddItemAsync(
            CustomerId,
            new AddBasketItemRequest { ProductId = 7, Quantity = 3 },
            TestContext.Current.CancellationToken);

        var item = Assert.Single(response.Items);
        Assert.Equal("Fresh Coffee", item.ProductName);
        Assert.Equal(4.50m, item.UnitPrice);
        Assert.Equal(5, item.Quantity);
    }

    [Fact]
    public async Task AddItemAsync_WhenProductDoesNotExist_ThrowsAndDoesNotSave()
    {
        _productService
            .Setup(service => service.GetByIdAsync(88, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ProductDetails?)null);

        await Assert.ThrowsAsync<ProductNotFoundException>(() =>
            CreateService().AddItemAsync(
                CustomerId,
                new AddBasketItemRequest { ProductId = 88, Quantity = 1 },
                TestContext.Current.CancellationToken));

        _basketRepository.Verify(
            repository => repository.SaveAsync(It.IsAny<BasketEntity>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task AddItemAsync_WhenProductIsUnavailable_ThrowsAndDoesNotSave()
    {
        SetupProduct(stock: 0);

        await Assert.ThrowsAsync<ProductUnavailableException>(() =>
            CreateService().AddItemAsync(
                CustomerId,
                new AddBasketItemRequest { ProductId = 7, Quantity = 1 },
                TestContext.Current.CancellationToken));

        _basketRepository.Verify(
            repository => repository.SaveAsync(It.IsAny<BasketEntity>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task UpdateItemQuantityAsync_UpdatesAndSavesExistingBasket()
    {
        var basket = CreateBasket();
        _basketRepository
            .Setup(repository => repository.GetByCustomerIdAsync(CustomerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(basket);
        _basketRepository
            .Setup(repository => repository.SaveAsync(basket, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var response = await CreateService().UpdateItemQuantityAsync(
            CustomerId,
            7,
            new UpdateBasketItemRequest { Quantity = 4 },
            TestContext.Current.CancellationToken);

        Assert.Equal(4, Assert.Single(response.Items).Quantity);
        Assert.Equal(13m, response.Total);
        _productService.VerifyNoOtherCalls();
        _basketRepository.Verify(
            repository => repository.SaveAsync(basket, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task UpdateItemQuantityAsync_WhenBasketDoesNotExist_ReturnsEmptyResponse()
    {
        _basketRepository
            .Setup(repository => repository.GetByCustomerIdAsync(CustomerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((BasketEntity?)null);

        var response = await CreateService().UpdateItemQuantityAsync(
            CustomerId,
            7,
            new UpdateBasketItemRequest { Quantity = 2 },
            TestContext.Current.CancellationToken);

        Assert.Empty(response.Items);
        _basketRepository.Verify(
            repository => repository.SaveAsync(It.IsAny<BasketEntity>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task RemoveItemAsync_WhenItemsRemain_SavesUpdatedBasket()
    {
        var basket = CreateBasket();
        basket.AddItem(8, "Tea", 2m, 1);
        _basketRepository
            .Setup(repository => repository.GetByCustomerIdAsync(CustomerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(basket);
        _basketRepository
            .Setup(repository => repository.SaveAsync(basket, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var response = await CreateService().RemoveItemAsync(
            CustomerId,
            7,
            TestContext.Current.CancellationToken);

        var item = Assert.Single(response.Items);
        Assert.Equal(8, item.ProductId);
        _basketRepository.Verify(
            repository => repository.SaveAsync(basket, It.IsAny<CancellationToken>()),
            Times.Once);
        _basketRepository.Verify(
            repository => repository.DeleteAsync(CustomerId, It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task RemoveItemAsync_WhenLastItemIsRemoved_DeletesBasket()
    {
        var basket = CreateBasket();
        _basketRepository
            .Setup(repository => repository.GetByCustomerIdAsync(CustomerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(basket);
        _basketRepository
            .Setup(repository => repository.DeleteAsync(CustomerId, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var response = await CreateService().RemoveItemAsync(
            CustomerId,
            7,
            TestContext.Current.CancellationToken);

        Assert.Empty(response.Items);
        _basketRepository.Verify(
            repository => repository.DeleteAsync(CustomerId, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task RemoveItemAsync_WhenBasketDoesNotExist_ReturnsEmptyResponse()
    {
        _basketRepository
            .Setup(repository => repository.GetByCustomerIdAsync(CustomerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((BasketEntity?)null);

        var response = await CreateService().RemoveItemAsync(
            CustomerId,
            7,
            TestContext.Current.CancellationToken);

        Assert.Empty(response.Items);
        _basketRepository.Verify(
            repository => repository.DeleteAsync(CustomerId, It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ClearBasketAsync_ClearsAndDeletesExistingBasket()
    {
        var basket = CreateBasket();
        _basketRepository
            .Setup(repository => repository.GetByCustomerIdAsync(CustomerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(basket);
        _basketRepository
            .Setup(repository => repository.DeleteAsync(CustomerId, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var response = await CreateService().ClearBasketAsync(
            CustomerId,
            TestContext.Current.CancellationToken);

        Assert.Empty(response.Items);
        _basketRepository.Verify(
            repository => repository.DeleteAsync(CustomerId, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ClearBasketAsync_WhenBasketDoesNotExist_ReturnsEmptyResponse()
    {
        _basketRepository
            .Setup(repository => repository.GetByCustomerIdAsync(CustomerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((BasketEntity?)null);

        var response = await CreateService().ClearBasketAsync(
            CustomerId,
            TestContext.Current.CancellationToken);

        Assert.Empty(response.Items);
        _basketRepository.Verify(
            repository => repository.DeleteAsync(CustomerId, It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private void SetupProduct(
        string name = "Coffee",
        decimal price = 3.25m,
        int stock = 5)
    {
        _productService
            .Setup(service => service.GetByIdAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProductDetails(7, name, price, stock));
    }

    private static BasketEntity CreateBasket()
    {
        var basket = new BasketEntity(CustomerId);
        basket.AddItem(7, "Coffee", 3.25m, 2);
        return basket;
    }
}
