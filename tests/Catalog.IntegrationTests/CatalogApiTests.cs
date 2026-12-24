using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Catalog.Domain.Entities;
using Xunit;

namespace Catalog.IntegrationTests;

public class CatalogApiTests : IAsyncLifetime
{
    private CatalogApiFactory _factory = null!;
    private HttpClient _client = null!;
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _factory = new CatalogApiFactory();
        _client = _factory.CreateClient();
        await _factory.InitializeDatabaseAsync();
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        await _factory.DisposeConnectionAsync();
    }

    [Fact]
    public async Task GetV1Products_ReturnsOkWithoutStockAvailable()
    {
        await _factory.AddProductAsync(CreateProduct("V1 item", 3));

        var response = await _client.GetAsync("/api/v1/products", CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken));
        var item = Assert.Single(json.RootElement.EnumerateArray());
        Assert.False(item.TryGetProperty("stockAvailable", out _));
    }

    [Fact]
    public async Task GetV2Products_ReturnsOkWithStockAvailable()
    {
        await _factory.AddProductAsync(CreateProduct("V2 item", 3));

        var response = await _client.GetAsync("/api/v2/products", CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken));
        var item = Assert.Single(json.RootElement.EnumerateArray());
        Assert.True(item.GetProperty("stockAvailable").GetBoolean());
    }

    [Fact]
    public async Task GetExistingProduct_ReturnsOk()
    {
        var product = await _factory.AddProductAsync(CreateProduct("Existing", 5));

        var response = await _client.GetAsync($"/api/v1/products/{product.Id}", CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetMissingProduct_ReturnsNotFound()
    {
        var response = await _client.GetAsync("/api/v1/products/9999", CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PostValidProduct_ReturnsCreatedAndPersistsProduct()
    {
        var request = new { name = "Created integration product", description = "Created by test", price = 12.50m, stock = 6 };

        var response = await _client.PostAsJsonAsync("/api/v1/products", request, CancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken));
        var id = json.RootElement.GetProperty("id").GetInt32();
        var persisted = await _factory.FindProductAsync(id);
        Assert.NotNull(persisted);
        Assert.Equal("Created integration product", persisted.Name);
        Assert.Equal(6, persisted.Stock);
    }

    [Fact]
    public async Task PostInvalidProduct_ReturnsBadRequest()
    {
        var request = new { name = "", description = "Invalid", price = 12.50m, stock = 1 };

        var response = await _client.PostAsJsonAsync("/api/v1/products", request, CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PutExistingProductWithZeroStock_ReturnsOkAndV2AvailabilityFalse()
    {
        var product = await _factory.AddProductAsync(CreateProduct("Before update", 5));
        var request = new { name = "After update", description = "Updated", price = 19.99m, stock = 0 };

        var response = await _client.PutAsJsonAsync($"/api/v2/products/{product.Id}", request, CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken));
        Assert.False(json.RootElement.GetProperty("stockAvailable").GetBoolean());
        var persisted = await _factory.FindProductAsync(product.Id);
        Assert.NotNull(persisted);
        Assert.Equal(0, persisted.Stock);
    }

    [Fact]
    public async Task PutMissingProduct_ReturnsNotFound()
    {
        var request = new { name = "Missing", description = "Updated", price = 19.99m, stock = 1 };

        var response = await _client.PutAsJsonAsync("/api/v1/products/9999", request, CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task DeleteExistingProduct_ReturnsNoContentAndProductCannotBeRead()
    {
        var product = await _factory.AddProductAsync(CreateProduct("To delete", 2));

        var deleteResponse = await _client.DeleteAsync($"/api/v1/products/{product.Id}", CancellationToken);
        var getResponse = await _client.GetAsync($"/api/v1/products/{product.Id}", CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, getResponse.StatusCode);
    }

    [Fact]
    public async Task DeleteMissingProduct_ReturnsNotFound()
    {
        var response = await _client.DeleteAsync("/api/v1/products/9999", CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task LiveHealthCheck_ReturnsOk()
    {
        var response = await _client.GetAsync("/health/live", CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ReadyHealthCheck_ReturnsOkWhenSqliteDatabaseIsAvailable()
    {
        var response = await _client.GetAsync("/health/ready", CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ResponseContainsGeneratedCorrelationId()
    {
        var response = await _client.GetAsync("/health/live", CancellationToken);

        Assert.True(response.Headers.TryGetValues("X-Correlation-ID", out var values));
        Assert.False(string.IsNullOrWhiteSpace(values!.Single()));
    }

    [Fact]
    public async Task ResponsePreservesSuppliedCorrelationId()
    {
        const string correlationId = "integration-test-correlation-id";
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add("X-Correlation-ID", correlationId);

        var response = await _client.SendAsync(request, CancellationToken);

        Assert.Equal(correlationId, response.Headers.GetValues("X-Correlation-ID").Single());
    }

    private static Product CreateProduct(string name, int stock) => new()
    {
        Name = name,
        Description = "Integration test product",
        Price = 10.25m,
        Stock = stock
    };
}
