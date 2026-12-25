using Ordering.Application.Models;

namespace Ordering.Application.Interfaces;

public interface IProductService
{
    Task<ProductDetails?> GetByIdAsync(int productId, CancellationToken cancellationToken);
}
