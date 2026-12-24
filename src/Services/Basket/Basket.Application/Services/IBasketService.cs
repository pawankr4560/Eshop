using Basket.Application.DTOs;

namespace Basket.Application.Services;

public interface IBasketService
{
    Task<BasketResponse> GetBasketAsync(
        string customerId,
        CancellationToken cancellationToken = default);

    Task<BasketResponse> AddItemAsync(
        string customerId,
        AddBasketItemRequest request,
        CancellationToken cancellationToken = default);

    Task<BasketResponse> UpdateItemQuantityAsync(
        string customerId,
        int productId,
        UpdateBasketItemRequest request,
        CancellationToken cancellationToken = default);

    Task<BasketResponse> RemoveItemAsync(
        string customerId,
        int productId,
        CancellationToken cancellationToken = default);

    Task<BasketResponse> ClearBasketAsync(
        string customerId,
        CancellationToken cancellationToken = default);
}
