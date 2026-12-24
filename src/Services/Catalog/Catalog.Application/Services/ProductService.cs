
using Catalog.Application.DTOs;
using Catalog.Domain.Entities;
using Catalog.Application.Repositories;
using Microsoft.Extensions.Logging;

namespace Catalog.Application.Services;

public class ProductService : IProductService
{
    private readonly IProductRepository _repository;
    private readonly ILogger<ProductService> _logger;

    public ProductService(
        IProductRepository repository,
        ILogger<ProductService> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    public async Task<List<ProductResponse>> GetAllAsync()
    {
        _logger.LogInformation("Fetching all products.");

        var products = await _repository.GetAllAsync();

        return products.Select(p => new ProductResponse
        {
            Id = p.Id,
            Name = p.Name,
            Description = p.Description,
            Price = p.Price,
            Stock = p.Stock
        }).ToList();
    }

    public async Task<ProductResponse?> GetByIdAsync(int id)
    {
        _logger.LogInformation(
            "Fetching product with ID: {ProductId}", id);

        var product = await _repository.GetByIdAsync(id);

        if (product == null)
        {
            _logger.LogWarning(
                "Product not found. ProductId: {ProductId}", id);

            return null;
        }

        return new ProductResponse
        {
            Id = product.Id,
            Name = product.Name,
            Description = product.Description,
            Price = product.Price,
            Stock = product.Stock
        };
    }

    public async Task<ProductResponse> AddAsync(CreateProductRequest request)
    {
        _logger.LogInformation(
            "Product creation started for {ProductName}",
            request.Name);

        if (string.IsNullOrWhiteSpace(request.Name))
            throw new ArgumentException("Product name is required.");

        if (request.Price <= 0)
            throw new ArgumentException("Product price must be greater than zero.");

        if (request.Stock < 0)
            throw new ArgumentException("Stock cannot be negative.");

        var existingProducts = await _repository.GetAllAsync();

        if (existingProducts.Any(p =>
            p.Name.Equals(request.Name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException("Product name already exists.");
        }

        var product = new Product
        {
            Name = request.Name,
            Description = request.Description,
            Price = request.Price,
            Stock = request.Stock
        };

        var createdProduct = await _repository.AddAsync(product);

        _logger.LogInformation(
            "Product created successfully. ProductId: {ProductId}",
            createdProduct.Id);

        return new ProductResponse
        {
            Id = createdProduct.Id,
            Name = createdProduct.Name,
            Description = createdProduct.Description,
            Price = createdProduct.Price,
            Stock = createdProduct.Stock
        };
    }

    public async Task<ProductResponse?> UpdateAsync(
        int id,
        UpdateProductRequest request)
    {
        _logger.LogInformation(
            "Product update started. ProductId: {ProductId}", id);

        if (string.IsNullOrWhiteSpace(request.Name))
            throw new ArgumentException("Product name is required.");

        if (request.Price <= 0)
            throw new ArgumentException("Product price must be greater than zero.");

        if (request.Stock < 0)
            throw new ArgumentException("Stock cannot be negative.");

        var updatedProduct = new Product
        {
            Name = request.Name,
            Description = request.Description,
            Price = request.Price,
            Stock = request.Stock
        };

        var product = await _repository.UpdateAsync(id, updatedProduct);

        if (product == null)
        {
            _logger.LogWarning(
                "Cannot update. Product not found. ProductId: {ProductId}",
                id);

            return null;
        }

        _logger.LogInformation(
            "Product updated successfully. ProductId: {ProductId}",
            product.Id);

        return new ProductResponse
        {
            Id = product.Id,
            Name = product.Name,
            Description = product.Description,
            Price = product.Price,
            Stock = product.Stock
        };
    }

    public async Task<bool> DeleteAsync(int id)
    {
        _logger.LogInformation(
            "Product deletion started. ProductId: {ProductId}", id);

        var deleted = await _repository.DeleteAsync(id);

        if (!deleted)
        {
            _logger.LogWarning(
                "Cannot delete. Product not found. ProductId: {ProductId}",
                id);

            return false;
        }

        _logger.LogInformation(
            "Product deleted successfully. ProductId: {ProductId}", id);

        return true;
    }
}
