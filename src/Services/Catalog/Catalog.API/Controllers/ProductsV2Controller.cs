using Asp.Versioning;
using Catalog.Application.DTOs;
using Catalog.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace Catalog.API.Controllers;

[ApiController]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}/products")]
public class ProductsV2Controller : ControllerBase
{
    private readonly IProductService _service;

    public ProductsV2Controller(IProductService service)
    {
        _service = service;
    }

    // GET: api/v2/products
    [HttpGet]
    public async Task<IActionResult> GetProducts()
    {
        var products = await _service.GetAllAsync();

        var response = products.Select(product => new ProductV2Response
        {
            Id = product.Id,
            Name = product.Name,
            Description = product.Description,
            Price = product.Price,
            Stock = product.Stock,
            StockAvailable = product.Stock > 0
        }).ToList();

        return Ok(response);
    }

    // GET: api/v2/products/1
    [HttpGet("{id}")]
    public async Task<IActionResult> GetProductById(int id)
    {
        var product = await _service.GetByIdAsync(id);

        if (product == null)
            return NotFound("Product not found");

        var response = new ProductV2Response
        {
            Id = product.Id,
            Name = product.Name,
            Description = product.Description,
            Price = product.Price,
            Stock = product.Stock,
            StockAvailable = product.Stock > 0
        };

        return Ok(response);
    }

    // POST: api/v2/products
    [HttpPost]
    public async Task<IActionResult> AddProduct(CreateProductRequest request)
    {
        var product = await _service.AddAsync(request);

        var response = new ProductV2Response
        {
            Id = product.Id,
            Name = product.Name,
            Description = product.Description,
            Price = product.Price,
            Stock = product.Stock,
            StockAvailable = product.Stock > 0
        };

        return CreatedAtAction(
            nameof(GetProductById),
            new { version = "2.0", id = product.Id },
            response
        );
    }

    // PUT: api/v2/products/1
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateProduct(
        int id,
        UpdateProductRequest request)
    {
        var product = await _service.UpdateAsync(id, request);

        if (product == null)
            return NotFound("Product not found");

        var response = new ProductV2Response
        {
            Id = product.Id,
            Name = product.Name,
            Description = product.Description,
            Price = product.Price,
            Stock = product.Stock,
            StockAvailable = product.Stock > 0
        };

        return Ok(response);
    }

    // DELETE: api/v2/products/1
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteProduct(int id)
    {
        var deleted = await _service.DeleteAsync(id);

        if (!deleted)
            return NotFound("Product not found");

        return NoContent();
    }
}
