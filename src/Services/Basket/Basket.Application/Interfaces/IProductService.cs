using Basket.Application.Models;

namespace Basket.Application.Interfaces;

public interface IProductService
{
    Task<ProductDetails?> GetByIdAsync(
        int productId,
        CancellationToken cancellationToken = default);
}
