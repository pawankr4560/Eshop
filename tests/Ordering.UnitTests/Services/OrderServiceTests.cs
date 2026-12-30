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

    private OrderService CreateService(string currency = "INR") => new(
        _orderRepository.Object,
        _productService.Object,
        new FixedCurrencyProvider(currency));

    [Fact]
    public async Task CreateOrderAsync_UsesCatalogDetailsAndPersistsOrder()
    {
        SetupProduct(7, "Coffee", 3.25m, 8);
        SetupProduct(9, "Tea", 5m, 2);
        Order? addedOrder = null;
        EShop.Contracts.Events.OrderCreatedIntegrationEvent? addedEvent = null;
        OrderSaga? addedSaga = null;
        EShop.Contracts.Events.InventoryReservationRequestedIntegrationEvent? reservationEvent = null;
        _orderRepository
            .Setup(repository => repository.AddOrderSagaWithOutboxAsync(
                It.IsAny<Order>(),
                It.IsAny<OrderSaga>(),
                It.IsAny<EShop.Contracts.Events.OrderCreatedIntegrationEvent>(),
                It.IsAny<EShop.Contracts.Events.InventoryReservationRequestedIntegrationEvent>(),
                It.IsAny<CancellationToken>()))
            .Callback<Order, OrderSaga, EShop.Contracts.Events.OrderCreatedIntegrationEvent, EShop.Contracts.Events.InventoryReservationRequestedIntegrationEvent, CancellationToken>((order, saga, integrationEvent, reservationRequested, _) =>
            {
                addedOrder = order;
                addedSaga = saga;
                addedEvent = integrationEvent;
                reservationEvent = reservationRequested;
            })
            .Returns(Task.CompletedTask);

        var response = await CreateService().CreateOrderAsync(CustomerId, Request((7, 2), (9, 1)), Token);

        Assert.NotNull(addedOrder);
        Assert.NotNull(addedSaga);
        Assert.NotNull(reservationEvent);
        Assert.Equal(addedOrder.OrderId, addedSaga.OrderId);
        Assert.Equal(OrderSagaState.AwaitingInventoryReservation, addedSaga.State);
        Assert.Equal(addedSaga.ReservationId, reservationEvent.ReservationId);
        Assert.Equal(addedOrder.OrderId, reservationEvent.OrderId);
        Assert.Equal(new[] { (7, 2), (9, 1) }, reservationEvent.Items.Select(item => (item.ProductId, item.Quantity)));
        Assert.Equal(CustomerId, addedOrder.CustomerId);
        Assert.Equal("INR", addedOrder.Currency);
        Assert.Equal(11.5m, response.TotalAmount);
        var coffee = Assert.Single(response.Items, item => item.ProductId == 7);
        Assert.Equal("Coffee", coffee.ProductName);
        Assert.Equal(3.25m, coffee.UnitPrice);
        Assert.Equal(2, coffee.Quantity);
        Assert.Equal(6.5m, coffee.LineTotal);
        Assert.Equal(OrderStatus.Pending, response.OrderStatus);
        Assert.Equal(PaymentStatus.Pending, response.PaymentStatus);
        _orderRepository.Verify(repository => repository.AddOrderSagaWithOutboxAsync(
            addedOrder,
            addedSaga,
            It.Is<EShop.Contracts.Events.OrderCreatedIntegrationEvent>(integrationEvent =>
                integrationEvent.EventId != Guid.Empty &&
                integrationEvent.OrderId == addedOrder.OrderId &&
                integrationEvent.CustomerId == CustomerId &&
                integrationEvent.TotalAmount == 11.5m &&
                integrationEvent.Items.Count == 2),
            It.IsAny<EShop.Contracts.Events.InventoryReservationRequestedIntegrationEvent>(),
            Token), Times.Once);
        Assert.NotNull(addedEvent);
        Assert.Equal(addedOrder.OrderId, addedEvent.OrderId);
    }

    [Fact]
    public async Task CreateOrderAsync_PersistsCurrencyFromConfiguredProvider()
    {
        SetupProduct(7, "Coffee", 3.25m, 8);
        Order? created = null;
        _orderRepository
            .Setup(repository => repository.AddOrderSagaWithOutboxAsync(
                It.IsAny<Order>(), It.IsAny<OrderSaga>(), It.IsAny<EShop.Contracts.Events.OrderCreatedIntegrationEvent>(),
                It.IsAny<EShop.Contracts.Events.InventoryReservationRequestedIntegrationEvent>(), It.IsAny<CancellationToken>()))
            .Callback<Order, OrderSaga, EShop.Contracts.Events.OrderCreatedIntegrationEvent,
                EShop.Contracts.Events.InventoryReservationRequestedIntegrationEvent, CancellationToken>(
                (order, _, _, _, _) => created = order)
            .Returns(Task.CompletedTask);

        await CreateService("EUR").CreateOrderAsync(CustomerId, Request((7, 1)), Token);

        Assert.Equal("EUR", created!.Currency);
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

        _orderRepository.Verify(repository => repository.AddOrderSagaWithOutboxAsync(It.IsAny<Order>(), It.IsAny<OrderSaga>(), It.IsAny<EShop.Contracts.Events.OrderCreatedIntegrationEvent>(), It.IsAny<EShop.Contracts.Events.InventoryReservationRequestedIntegrationEvent>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateOrderAsync_RejectsInsufficientStock()
    {
        SetupProduct(7, "Coffee", 3.25m, 1);

        await Assert.ThrowsAsync<InsufficientStockException>(() =>
            CreateService().CreateOrderAsync(CustomerId, Request((7, 2)), Token));

        _orderRepository.Verify(repository => repository.AddOrderSagaWithOutboxAsync(It.IsAny<Order>(), It.IsAny<OrderSaga>(), It.IsAny<EShop.Contracts.Events.OrderCreatedIntegrationEvent>(), It.IsAny<EShop.Contracts.Events.InventoryReservationRequestedIntegrationEvent>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateOrderAsync_PropagatesAtomicPersistenceFailure()
    {
        SetupProduct(7, "Coffee", 3.25m, 8);
        _orderRepository
            .Setup(repository => repository.AddOrderSagaWithOutboxAsync(
                It.IsAny<Order>(), It.IsAny<OrderSaga>(), It.IsAny<EShop.Contracts.Events.OrderCreatedIntegrationEvent>(),
                It.IsAny<EShop.Contracts.Events.InventoryReservationRequestedIntegrationEvent>(), Token))
            .ThrowsAsync(new InvalidOperationException("Database unavailable."));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService().CreateOrderAsync(CustomerId, Request((7, 1)), Token));

        Assert.Equal("Database unavailable.", exception.Message);
        _orderRepository.Verify(repository => repository.AddOrderSagaWithOutboxAsync(
            It.IsAny<Order>(), It.IsAny<OrderSaga>(), It.IsAny<EShop.Contracts.Events.OrderCreatedIntegrationEvent>(),
            It.IsAny<EShop.Contracts.Events.InventoryReservationRequestedIntegrationEvent>(), Token), Times.Once);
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
        return Order.Create(customerId, address, [new OrderItem(7, "Coffee", 3.25m, 2)], "INR");
    }

    private sealed class FixedCurrencyProvider(string currency) : IOrderCurrencyProvider
    {
        public string Currency => currency;
    }
}
