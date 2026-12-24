using System.Net;
using Basket.Infrastructure.Services;
using Xunit;

namespace Basket.IntegrationTests.Infrastructure;

public sealed class CatalogProductServiceTests
{
    [Fact]
    public async Task GetByIdAsync_MapsCatalogV1ProductResponse()
    {
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://catalog.test/api/v1/products/17", request.RequestUri?.ToString());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"id\":17,\"name\":\"Tea\",\"description\":\"Green tea\",\"price\":2.75,\"stock\":8}",
                    System.Text.Encoding.UTF8,
                    "application/json")
            });
        });
        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://catalog.test/") };
        var service = new CatalogProductService(httpClient);

        var product = await service.GetByIdAsync(17, TestContext.Current.CancellationToken);

        Assert.NotNull(product);
        Assert.Equal(17, product.ProductId);
        Assert.Equal("Tea", product.Name);
        Assert.Equal(2.75m, product.Price);
        Assert.Equal(8, product.Stock);
    }

    [Fact]
    public async Task GetByIdAsync_WhenCatalogReturnsNotFound_ReturnsNull()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));
        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://catalog.test/") };
        var service = new CatalogProductService(httpClient);

        var product = await service.GetByIdAsync(17, TestContext.Current.CancellationToken);

        Assert.Null(product);
    }

    [Fact]
    public async Task GetByIdAsync_WhenCatalogReturnsOtherFailure_ThrowsHttpRequestException()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://catalog.test/") };
        var service = new CatalogProductService(httpClient);

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() =>
            service.GetByIdAsync(17, TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, exception.StatusCode);
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> sendAsync)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            return sendAsync(request, cancellationToken);
        }
    }
}
