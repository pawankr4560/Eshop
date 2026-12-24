
using Catalog.Application.DTOs;

namespace Catalog.Application.Services;

public interface IProductService
{
    Task<List<ProductResponse>> GetAllAsync();

    Task<ProductResponse?> GetByIdAsync(int id);

    Task<ProductResponse> AddAsync(CreateProductRequest request);

    Task<ProductResponse?> UpdateAsync(int id, UpdateProductRequest request);

    Task<bool> DeleteAsync(int id);
}
