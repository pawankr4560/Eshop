using System.Net;
using System.Net.Http.Json;
using Basket.Application.Interfaces;
using Basket.Application.Models;

namespace Basket.Infrastructure.Services;

public sealed class CatalogProductService : IProductService
{
    private readonly HttpClient _httpClient;

    public CatalogProductService(HttpClient httpClient)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    }

    public async Task<ProductDetails?> GetByIdAsync(
        int productId,
        CancellationToken cancellationToken = default)
    {
        if (productId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(productId), "Product ID must be positive.");
        }

        using var response = await _httpClient.GetAsync(
            $"api/v1/products/{productId}",
            cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        var product = await response.Content.ReadFromJsonAsync<CatalogProductResponse>(
            cancellationToken: cancellationToken);
        if (product is null)
        {
            throw new InvalidDataException("Catalog returned an empty product response.");
        }

        return new ProductDetails(product.Id, product.Name, product.Price, product.Stock);
    }

    private sealed class CatalogProductResponse
    {
        public int Id { get; init; }

        public string Name { get; init; } = string.Empty;

        public decimal Price { get; init; }

        public int Stock { get; init; }
    }
}
