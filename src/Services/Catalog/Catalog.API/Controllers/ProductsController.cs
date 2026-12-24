
using Asp.Versioning;
using Catalog.Application.DTOs;
using Catalog.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace Catalog.API.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/products")]
public class ProductsController : ControllerBase
{
    private readonly IProductService _service;

    public ProductsController(IProductService service)
    {
        _service = service;
    }

    // GET: api/v1/products
    [HttpGet]
    public async Task<IActionResult> GetProducts()
    {
        var products = await _service.GetAllAsync();
        return Ok(products);
    }

    // GET: api/v1/products/1
    [HttpGet("{id}")]
    public async Task<IActionResult> GetProductById(int id)
    {
        var product = await _service.GetByIdAsync(id);

        if (product == null)
            return NotFound("Product not found");

        return Ok(product);
    }

    // POST: api/v1/products
    [HttpPost]
    public async Task<IActionResult> AddProduct(CreateProductRequest request)
    {
        var createdProduct = await _service.AddAsync(request);

        return CreatedAtAction(
            nameof(GetProductById),
            new { version = "1.0", id = createdProduct.Id },
            createdProduct
        );
    }

    // PUT: api/v1/products/1
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateProduct(
        int id,
        UpdateProductRequest request)
    {
        var product = await _service.UpdateAsync(id, request);

        if (product == null)
            return NotFound("Product not found");

        return Ok(product);
    }

    // DELETE: api/v1/products/1
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteProduct(int id)
    {
        var deleted = await _service.DeleteAsync(id);

        if (!deleted)
            return NotFound("Product not found");

        return NoContent();
    }
}
