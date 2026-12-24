using Catalog.Application.DTOs;
using Catalog.Application.Repositories;
using Catalog.Application.Services;
using Catalog.Domain.Entities;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace Catalog.UnitTests;

public class ProductServiceTests
{
    private readonly Mock<IProductRepository> _repository = new();
    private readonly Mock<ILogger<ProductService>> _logger = new();
    private ProductService CreateService() => new(_repository.Object, _logger.Object);

    [Fact]
    public async Task GetAllAsync_ReturnsMappedProducts()
    {
        var products = new List<Product> { CreateProduct(1, "Keyboard") };
        _repository.Setup(r => r.GetAllAsync()).ReturnsAsync(products);

        var result = await CreateService().GetAllAsync();

        var item = Assert.Single(result);
        Assert.Equal(1, item.Id);
        Assert.Equal("Keyboard", item.Name);
        Assert.Equal(25.50m, item.Price);
        Assert.Equal(4, item.Stock);
        _repository.Verify(r => r.GetAllAsync(), Times.Once);
    }

    [Fact]
    public async Task GetAllAsync_ReturnsEmptyListWhenRepositoryIsEmpty()
    {
        _repository.Setup(r => r.GetAllAsync()).ReturnsAsync(new List<Product>());

        var result = await CreateService().GetAllAsync();

        Assert.Empty(result);
        _repository.Verify(r => r.GetAllAsync(), Times.Once);
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsMappedProductWhenItExists()
    {
        _repository.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(CreateProduct(1, "Keyboard"));

        var result = await CreateService().GetByIdAsync(1);

        Assert.NotNull(result);
        Assert.Equal(1, result.Id);
        Assert.Equal("Keyboard", result.Name);
        _repository.Verify(r => r.GetByIdAsync(1), Times.Once);
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsNullWhenProductIsMissing()
    {
        _repository.Setup(r => r.GetByIdAsync(7)).ReturnsAsync((Product?)null);

        var result = await CreateService().GetByIdAsync(7);

        Assert.Null(result);
        _repository.Verify(r => r.GetByIdAsync(7), Times.Once);
    }

    [Fact]
    public async Task AddAsync_CreatesValidProduct()
    {
        _repository.Setup(r => r.GetAllAsync()).ReturnsAsync(new List<Product>());
        _repository.Setup(r => r.AddAsync(It.IsAny<Product>()))
            .ReturnsAsync((Product p) => { p.Id = 12; return p; });
        var request = new CreateProductRequest { Name = "Mouse", Description = "Wireless", Price = 19.99m, Stock = 8 };

        var result = await CreateService().AddAsync(request);

        Assert.Equal(12, result.Id);
        Assert.Equal("Mouse", result.Name);
        Assert.Equal("Wireless", result.Description);
        Assert.Equal(19.99m, result.Price);
        Assert.Equal(8, result.Stock);
        _repository.Verify(r => r.GetAllAsync(), Times.Once);
        _repository.Verify(r => r.AddAsync(It.Is<Product>(p =>
            p.Name == "Mouse" && p.Description == "Wireless" && p.Price == 19.99m && p.Stock == 8)), Times.Once);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task AddAsync_RejectsInvalidProductNames(string name)
    {
        var request = new CreateProductRequest { Name = name, Price = 1, Stock = 0 };

        var error = await Assert.ThrowsAsync<ArgumentException>(() => CreateService().AddAsync(request));

        Assert.Equal("Product name is required.", error.Message);
        _repository.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-0.01)]
    public async Task AddAsync_RejectsInvalidPrices(decimal price)
    {
        var request = new CreateProductRequest { Name = "Valid", Price = price, Stock = 0 };

        var error = await Assert.ThrowsAsync<ArgumentException>(() => CreateService().AddAsync(request));

        Assert.Equal("Product price must be greater than zero.", error.Message);
        _repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AddAsync_RejectsNegativeStock()
    {
        var request = new CreateProductRequest { Name = "Valid", Price = 1, Stock = -1 };

        var error = await Assert.ThrowsAsync<ArgumentException>(() => CreateService().AddAsync(request));

        Assert.Equal("Stock cannot be negative.", error.Message);
        _repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AddAsync_RejectsDuplicateProductNamesIgnoringCase()
    {
        _repository.Setup(r => r.GetAllAsync()).ReturnsAsync(new List<Product> { CreateProduct(1, "Mouse") });
        var request = new CreateProductRequest { Name = "mouse", Price = 1, Stock = 0 };

        var error = await Assert.ThrowsAsync<ArgumentException>(() => CreateService().AddAsync(request));

        Assert.Equal("Product name already exists.", error.Message);
        _repository.Verify(r => r.GetAllAsync(), Times.Once);
        _repository.Verify(r => r.AddAsync(It.IsAny<Product>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_UpdatesExistingProduct()
    {
        _repository.Setup(r => r.UpdateAsync(3, It.IsAny<Product>()))
            .ReturnsAsync((int id, Product p) => { p.Id = id; return p; });
        var request = new UpdateProductRequest { Name = "Updated", Description = "New", Price = 30, Stock = 2 };

        var result = await CreateService().UpdateAsync(3, request);

        Assert.NotNull(result);
        Assert.Equal(3, result.Id);
        Assert.Equal("Updated", result.Name);
        Assert.Equal("New", result.Description);
        Assert.Equal(30, result.Price);
        Assert.Equal(2, result.Stock);
        _repository.Verify(r => r.UpdateAsync(3, It.Is<Product>(p =>
            p.Name == "Updated" && p.Description == "New" && p.Price == 30 && p.Stock == 2)), Times.Once);
    }

    [Fact]
    public async Task UpdateAsync_ReturnsNullWhenProductIsMissing()
    {
        _repository.Setup(r => r.UpdateAsync(22, It.IsAny<Product>())).ReturnsAsync((Product?)null);
        var request = new UpdateProductRequest { Name = "Updated", Price = 30, Stock = 2 };

        var result = await CreateService().UpdateAsync(22, request);

        Assert.Null(result);
        _repository.Verify(r => r.UpdateAsync(22, It.IsAny<Product>()), Times.Once);
    }

    [Fact]
    public async Task DeleteAsync_ReturnsTrueWhenProductIsDeleted()
    {
        _repository.Setup(r => r.DeleteAsync(5)).ReturnsAsync(true);

        var result = await CreateService().DeleteAsync(5);

        Assert.True(result);
        _repository.Verify(r => r.DeleteAsync(5), Times.Once);
    }

    [Fact]
    public async Task DeleteAsync_ReturnsFalseWhenProductIsMissing()
    {
        _repository.Setup(r => r.DeleteAsync(5)).ReturnsAsync(false);

        var result = await CreateService().DeleteAsync(5);

        Assert.False(result);
        _repository.Verify(r => r.DeleteAsync(5), Times.Once);
    }

    private static Product CreateProduct(int id, string name) => new()
    {
        Id = id,
        Name = name,
        Description = "Sample description",
        Price = 25.50m,
        Stock = 4
    };
}
