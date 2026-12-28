using Moq;
using Ordering.Application.DTOs;
using Ordering.Application.Exceptions;
using Ordering.Application.Interfaces;
using Ordering.Application.Models;
using Ordering.Application.Services;
using Ordering.Domain.Entities;
using Ordering.Domain.Enums;
using Ordering.Domain.ValueObjects;
using Xunit;

namespace Ordering.UnitTests.Services;

public sealed class OrderServiceTests
{
    private const string CustomerId = "customer-1";

    private readonly Mock<IOrderRepository> _orderRepository = new();
    private readonly Mock<IProductService> _productService = new();

    private OrderService CreateService() => new(_orderRepository.Object, _productService.Object);

    [Fact]
    public async Task CreateOrderAsync_UsesCatalogDetailsAndPersistsOrder()
    {
        SetupProduct(7, "Coffee", 3.25m, 8);
        SetupProduct(9, "Tea", 5m, 2);
        Order? addedOrder = null;
        _orderRepository
            .Setup(repository => repository.AddAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>()))
            .Callback<Order, CancellationToken>((order, _) => addedOrder = order)
            .Returns(Task.CompletedTask);
        _orderRepository
            .Setup(repository => repository.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var response = await CreateService().CreateOrderAsync(CustomerId, Request((7, 2), (9, 1)), Token);

        Assert.NotNull(addedOrder);
        Assert.Equal(CustomerId, addedOrder.CustomerId);
        Assert.Equal(11.5m, response.TotalAmount);
        var coffee = Assert.Single(response.Items, item => item.ProductId == 7);
        Assert.Equal("Coffee", coffee.ProductName);
        Assert.Equal(3.25m, coffee.UnitPrice);
        Assert.Equal(2, coffee.Quantity);
        Assert.Equal(6.5m, coffee.LineTotal);
        Assert.Equal(OrderStatus.Pending, response.OrderStatus);
        Assert.Equal(PaymentStatus.Pending, response.PaymentStatus);
        _orderRepository.Verify(repository => repository.AddAsync(addedOrder, Token), Times.Once);
        _orderRepository.Verify(repository => repository.SaveChangesAsync(Token), Times.Once);
    }

    [Fact]
    public async Task CreateOrderAsync_RejectsEmptyOrder()
    {
        var exception = await Assert.ThrowsAsync<OrderValidationException>(() =>
            CreateService().CreateOrderAsync(CustomerId, Request(), Token));

        Assert.Contains("at least one", exception.Message);
        _productService.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CreateOrderAsync_RejectsDuplicateProductIds()
    {
        var exception = await Assert.ThrowsAsync<OrderValidationException>(() =>
            CreateService().CreateOrderAsync(CustomerId, Request((7, 1), (7, 2)), Token));

        Assert.Contains("duplicate", exception.Message);
        _productService.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CreateOrderAsync_RejectsMissingProduct()
    {
        _productService
            .Setup(service => service.GetByIdAsync(7, Token))
            .ReturnsAsync((ProductDetails?)null);

        await Assert.ThrowsAsync<ProductNotFoundException>(() =>
            CreateService().CreateOrderAsync(CustomerId, Request((7, 1)), Token));

        _orderRepository.Verify(repository => repository.AddAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateOrderAsync_RejectsInsufficientStock()
    {
        SetupProduct(7, "Coffee", 3.25m, 1);

        await Assert.ThrowsAsync<InsufficientStockException>(() =>
            CreateService().CreateOrderAsync(CustomerId, Request((7, 2)), Token));

        _orderRepository.Verify(repository => repository.AddAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetOrderByIdAsync_ReturnsOwnedOrder()
    {
        var order = CreateOrder(CustomerId);
        _orderRepository
            .Setup(repository => repository.GetByIdAsync(order.OrderId, Token))
            .ReturnsAsync(order);

        var response = await CreateService().GetOrderByIdAsync(CustomerId, order.OrderId, Token);

        Assert.Equal(order.OrderId, response.OrderId);
        Assert.Equal(CustomerId, response.CustomerId);
        Assert.Equal(order.TotalAmount, response.TotalAmount);
    }

    [Fact]
    public async Task GetOrderByIdAsync_DoesNotRevealAnotherCustomersOrder()
    {
        var order = CreateOrder("other-customer");
        _orderRepository
            .Setup(repository => repository.GetByIdAsync(order.OrderId, Token))
            .ReturnsAsync(order);

        await Assert.ThrowsAsync<OrderNotFoundException>(() =>
            CreateService().GetOrderByIdAsync(CustomerId, order.OrderId, Token));
    }

    [Fact]
    public async Task GetOrdersByCustomerAsync_ReturnsOnlyCustomersOrders()
    {
        var ownOrder = CreateOrder(CustomerId);
        var otherOrder = CreateOrder("other-customer");
        _orderRepository
            .Setup(repository => repository.GetByCustomerIdAsync(CustomerId, Token))
            .ReturnsAsync((IReadOnlyCollection<Order>)[ownOrder, otherOrder]);

        var response = await CreateService().GetOrdersByCustomerAsync(CustomerId, Token);

        Assert.Equal(ownOrder.OrderId, Assert.Single(response).OrderId);
    }

    [Fact]
    public async Task CancelOrderAsync_CancelsAndPersistsOwnedOrder()
    {
        var order = CreateOrder(CustomerId);
        _orderRepository
            .Setup(repository => repository.GetByIdAsync(order.OrderId, Token))
            .ReturnsAsync(order);
        _orderRepository
            .Setup(repository => repository.SaveChangesAsync(Token))
            .Returns(Task.CompletedTask);

        var response = await CreateService().CancelOrderAsync(CustomerId, order.OrderId, Token);

        Assert.Equal(OrderStatus.Cancelled, response.OrderStatus);
        _orderRepository.Verify(repository => repository.SaveChangesAsync(Token), Times.Once);
    }

    [Fact]
    public async Task CancelOrderAsync_RejectsAlreadyCancelledOrder()
    {
        var order = CreateOrder(CustomerId);
        order.Cancel();
        _orderRepository
            .Setup(repository => repository.GetByIdAsync(order.OrderId, Token))
            .ReturnsAsync(order);

        await Assert.ThrowsAsync<OrderValidationException>(() =>
            CreateService().CancelOrderAsync(CustomerId, order.OrderId, Token));

        _orderRepository.Verify(repository => repository.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private void SetupProduct(int productId, string name, decimal price, int stock) =>
        _productService
            .Setup(service => service.GetByIdAsync(productId, Token))
            .ReturnsAsync(new ProductDetails(productId, name, price, stock));

    private static CreateOrderRequest Request(params (int ProductId, int Quantity)[] items) => new()
    {
        ShippingAddress = new AddressRequest
        {
            FullName = "Customer One",
            AddressLine = "123 Main Street",
            City = "City",
            State = "State",
            Country = "Country",
            PostalCode = "12345"
        },
        Items = items.Select(item => new CreateOrderItemRequest
        {
            ProductId = item.ProductId,
            Quantity = item.Quantity
        }).ToArray()
    };

    private static Order CreateOrder(string customerId)
    {
        var address = new Address("Customer", "123 Main Street", "City", "State", "Country", "12345");
        return Order.Create(customerId, address, [new OrderItem(7, "Coffee", 3.25m, 2)]);
    }
}
