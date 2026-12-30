using Ordering.Application.DTOs;
using Ordering.Application.Exceptions;
using Ordering.Application.Interfaces;
using Ordering.Domain.Entities;
using Ordering.Domain.ValueObjects;
using EShop.Contracts.Events;

namespace Ordering.Application.Services;

public sealed class OrderService : IOrderService
{
    private readonly IOrderRepository _orderRepository;
    private readonly IProductService _productService;
    private readonly IOrderCurrencyProvider _currencyProvider;

    public OrderService(
        IOrderRepository orderRepository,
        IProductService productService,
        IOrderCurrencyProvider currencyProvider)
    {
        _orderRepository = orderRepository;
        _productService = productService;
        _currencyProvider = currencyProvider;
    }

    public async Task<OrderResponse> CreateOrderAsync(
        string customerId,
        CreateOrderRequest request,
        CancellationToken cancellationToken)
    {
        ValidateCustomerId(customerId);
        if (request is null)
        {
            throw new OrderValidationException("Order request is required.");
        }

        if (request.ShippingAddress is null)
        {
            throw new OrderValidationException("Shipping address is required.");
        }

        if (request.Items is null || request.Items.Count == 0)
        {
            throw new OrderValidationException("An order must contain at least one item.");
        }

        if (request.Items.Any(item => item is null))
        {
            throw new OrderValidationException("Order items cannot contain null values.");
        }

        if (request.Items.GroupBy(item => item.ProductId).Any(group => group.Count() > 1))
        {
            throw new OrderValidationException("An order cannot contain duplicate product IDs.");
        }

        var orderItems = new List<OrderItem>(request.Items.Count);
        foreach (var requestItem in request.Items)
        {
            if (requestItem.ProductId <= 0)
            {
                throw new OrderValidationException("Product ID must be positive.");
            }

            if (requestItem.Quantity <= 0)
            {
                throw new OrderValidationException("Quantity must be greater than zero.");
            }

            var product = await _productService.GetByIdAsync(requestItem.ProductId, cancellationToken);
            if (product is null)
            {
                throw new ProductNotFoundException(requestItem.ProductId);
            }

            if (product.AvailableStock < requestItem.Quantity)
            {
                throw new InsufficientStockException(product.ProductId);
            }

            try
            {
                orderItems.Add(new OrderItem(
                    product.ProductId,
                    product.ProductName,
                    product.UnitPrice,
                    requestItem.Quantity));
            }
            catch (ArgumentException)
            {
                throw new OrderValidationException("Catalog product details are invalid.");
            }
            catch (OverflowException)
            {
                throw new OrderValidationException("Order item amount is outside the supported range.");
            }
        }

        Address shippingAddress;
        try
        {
            shippingAddress = new Address(
                request.ShippingAddress.FullName,
                request.ShippingAddress.AddressLine,
                request.ShippingAddress.City,
                request.ShippingAddress.State,
                request.ShippingAddress.Country,
                request.ShippingAddress.PostalCode);
        }
        catch (ArgumentException)
        {
            throw new OrderValidationException("Shipping address contains invalid or missing fields.");
        }

        Order order;
        try
        {
            order = Order.Create(customerId, shippingAddress, orderItems, _currencyProvider.Currency);
        }
        catch (ArgumentException)
        {
            throw new OrderValidationException("Order details are invalid.");
        }
        catch (OverflowException)
        {
            throw new OrderValidationException("Order total is outside the supported range.");
        }

        var nowUtc = DateTimeOffset.UtcNow;
        var integrationEvent = new OrderCreatedIntegrationEvent(
            eventId: Guid.NewGuid(),
            orderId: order.OrderId,
            customerId: order.CustomerId,
            totalAmount: order.TotalAmount,
            items: order.Items.Select(item => new OrderItemCreatedIntegrationEvent(item.ProductId, item.Quantity)),
            occurredAtUtc: nowUtc);
        var reservationId = Guid.NewGuid();
        var paymentAttemptId = Guid.NewGuid();
        var saga = OrderSaga.Start(order.OrderId, reservationId, paymentAttemptId, nowUtc);
        var reservationRequestedEvent = new InventoryReservationRequestedIntegrationEvent(
            eventId: Guid.NewGuid(),
            orderId: order.OrderId,
            reservationId: reservationId,
            items: order.Items.Select(item => new InventoryReservationItem(item.ProductId, item.Quantity)).ToArray(),
            occurredAtUtc: nowUtc);
        await _orderRepository.AddOrderSagaWithOutboxAsync(
            order,
            saga,
            integrationEvent,
            reservationRequestedEvent,
            cancellationToken);

        return MapOrder(order);
    }

    public async Task<OrderResponse> GetOrderByIdAsync(
        string customerId,
        Guid orderId,
        CancellationToken cancellationToken)
    {
        ValidateCustomerId(customerId);
        var order = await _orderRepository.GetByIdAsync(orderId, cancellationToken);
        if (order is null || !string.Equals(order.CustomerId, customerId, StringComparison.Ordinal))
        {
            throw new OrderNotFoundException(orderId);
        }

        return MapOrder(order);
    }

    public async Task<IReadOnlyCollection<OrderResponse>> GetOrdersByCustomerAsync(
        string customerId,
        CancellationToken cancellationToken)
    {
        ValidateCustomerId(customerId);
        var orders = await _orderRepository.GetByCustomerIdAsync(customerId, cancellationToken);
        return orders
            .Where(order => string.Equals(order.CustomerId, customerId, StringComparison.Ordinal))
            .Select(MapOrder)
            .ToArray();
    }

    public async Task<OrderResponse> CancelOrderAsync(
        string customerId,
        Guid orderId,
        CancellationToken cancellationToken)
    {
        ValidateCustomerId(customerId);
        var order = await _orderRepository.GetByIdAsync(orderId, cancellationToken);
        if (order is null || !string.Equals(order.CustomerId, customerId, StringComparison.Ordinal))
        {
            throw new OrderNotFoundException(orderId);
        }

        try
        {
            order.Cancel();
        }
        catch (InvalidOperationException)
        {
            throw new OrderValidationException("Order cannot be cancelled in its current state.");
        }

        await _orderRepository.SaveChangesAsync(cancellationToken);
        return MapOrder(order);
    }

    private static OrderResponse MapOrder(Order order) => new()
    {
        OrderId = order.OrderId,
        CustomerId = order.CustomerId,
        OrderDate = order.OrderDate,
        ShippingAddress = new AddressResponse
        {
            FullName = order.ShippingAddress.FullName,
            AddressLine = order.ShippingAddress.AddressLine,
            City = order.ShippingAddress.City,
            State = order.ShippingAddress.State,
            Country = order.ShippingAddress.Country,
            PostalCode = order.ShippingAddress.PostalCode
        },
        Items = order.Items.Select(item => new OrderItemResponse
        {
            ProductId = item.ProductId,
            ProductName = item.ProductName,
            UnitPrice = item.UnitPrice,
            Quantity = item.Quantity,
            LineTotal = item.LineTotal
        }).ToArray(),
        TotalAmount = order.TotalAmount,
        OrderStatus = order.OrderStatus,
        PaymentStatus = order.PaymentStatus
    };

    private static void ValidateCustomerId(string customerId)
    {
        if (string.IsNullOrWhiteSpace(customerId))
        {
            throw new OrderValidationException("Customer ID is required.");
        }
    }
}
