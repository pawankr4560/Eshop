using BasketEntity = Basket.Domain.Entities.Basket;

namespace Basket.Application.Interfaces;

public interface IBasketRepository
{
    Task<BasketEntity?> GetByCustomerIdAsync(
        string customerId,
        CancellationToken cancellationToken = default);

    Task SaveAsync(
        BasketEntity basket,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(
        string customerId,
        CancellationToken cancellationToken = default);
}
