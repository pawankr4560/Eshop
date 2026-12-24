using Basket.Application.DTOs;
using Basket.Application.Exceptions;
using Basket.Application.Interfaces;
using Basket.Domain.Entities;

namespace Basket.Application.Services;

public sealed class BasketService : IBasketService
{
    private readonly IBasketRepository _basketRepository;
    private readonly IProductService _productService;

    public BasketService(IBasketRepository basketRepository, IProductService productService)
    {
        _basketRepository = basketRepository;
        _productService = productService;
    }

    public async Task<BasketResponse> GetBasketAsync(
        string customerId,
        CancellationToken cancellationToken = default)
    {
        ValidateCustomerId(customerId);
        var basket = await _basketRepository.GetByCustomerIdAsync(customerId, cancellationToken);
        return MapBasket(basket ?? new Basket.Domain.Entities.Basket(customerId));
    }

    public async Task<BasketResponse> AddItemAsync(
        string customerId,
        AddBasketItemRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidateCustomerId(customerId);
        ArgumentNullException.ThrowIfNull(request);

        var product = await _productService.GetByIdAsync(request.ProductId, cancellationToken);
        if (product is null)
        {
            throw new ProductNotFoundException(request.ProductId);
        }

        if (product.Stock <= 0)
        {
            throw new ProductUnavailableException(product.ProductId);
        }

        var basket = await _basketRepository.GetByCustomerIdAsync(customerId, cancellationToken)
            ?? new Basket.Domain.Entities.Basket(customerId);

        basket.AddItem(product.ProductId, product.Name, product.Price, request.Quantity);
        await _basketRepository.SaveAsync(basket, cancellationToken);
        return MapBasket(basket);
    }

    public async Task<BasketResponse> UpdateItemQuantityAsync(
        string customerId,
        int productId,
        UpdateBasketItemRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidateCustomerId(customerId);
        ArgumentNullException.ThrowIfNull(request);

        var basket = await _basketRepository.GetByCustomerIdAsync(customerId, cancellationToken);
        if (basket is null)
        {
            return MapBasket(new Basket.Domain.Entities.Basket(customerId));
        }

        basket.UpdateItemQuantity(productId, request.Quantity);
        await _basketRepository.SaveAsync(basket, cancellationToken);
        return MapBasket(basket);
    }

    public async Task<BasketResponse> RemoveItemAsync(
        string customerId,
        int productId,
        CancellationToken cancellationToken = default)
    {
        ValidateCustomerId(customerId);

        var basket = await _basketRepository.GetByCustomerIdAsync(customerId, cancellationToken);
        if (basket is null)
        {
            return MapBasket(new Basket.Domain.Entities.Basket(customerId));
        }

        if (!basket.RemoveItem(productId))
        {
            return MapBasket(basket);
        }

        if (basket.Items.Count == 0)
        {
            await _basketRepository.DeleteAsync(customerId, cancellationToken);
        }
        else
        {
            await _basketRepository.SaveAsync(basket, cancellationToken);
        }

        return MapBasket(basket);
    }

    public async Task<BasketResponse> ClearBasketAsync(
        string customerId,
        CancellationToken cancellationToken = default)
    {
        ValidateCustomerId(customerId);

        var basket = await _basketRepository.GetByCustomerIdAsync(customerId, cancellationToken);
        if (basket is null)
        {
            return MapBasket(new Basket.Domain.Entities.Basket(customerId));
        }

        basket.Clear();
        await _basketRepository.DeleteAsync(customerId, cancellationToken);
        return MapBasket(basket);
    }

    private static BasketResponse MapBasket(Basket.Domain.Entities.Basket basket)
    {
        var items = basket.Items
            .Select(item => new BasketItemResponse
            {
                ProductId = item.ProductId,
                ProductName = item.ProductName,
                UnitPrice = item.UnitPrice,
                Quantity = item.Quantity,
                LineTotal = item.LineTotal
            })
            .ToArray();

        return new BasketResponse
        {
            CustomerId = basket.CustomerId,
            Items = items,
            Total = items.Sum(item => item.LineTotal)
        };
    }

    private static void ValidateCustomerId(string customerId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(customerId);
    }
}
