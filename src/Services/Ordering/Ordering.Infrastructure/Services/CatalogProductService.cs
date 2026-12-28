using System.Net;
using System.Net.Http.Json;
using Ordering.Application.Interfaces;
using Ordering.Application.Models;

namespace Ordering.Infrastructure.Services;

public sealed class CatalogProductService : IProductService
{
    private readonly HttpClient _httpClient;

    public CatalogProductService(HttpClient httpClient)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    }

    public async Task<ProductDetails?> GetByIdAsync(int productId, CancellationToken cancellationToken)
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

        CatalogProductResponse? product;
        try
        {
            product = await response.Content.ReadFromJsonAsync<CatalogProductResponse>(
                cancellationToken: cancellationToken);
        }
        catch (System.Text.Json.JsonException exception)
        {
            throw new InvalidDataException("Catalog returned a malformed product response.", exception);
        }

        if (product is null ||
            product.Id <= 0 ||
            string.IsNullOrWhiteSpace(product.Name) ||
            product.Price <= 0 ||
            product.Stock < 0)
        {
            throw new InvalidDataException("Catalog returned invalid product details.");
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
