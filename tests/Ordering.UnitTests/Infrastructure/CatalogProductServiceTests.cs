using System.Net;
using Ordering.Infrastructure.Services;
using Xunit;

namespace Ordering.UnitTests.Infrastructure;

public sealed class CatalogProductServiceTests
{
    [Fact]
    public async Task GetByIdAsync_MapsCatalogProductFields()
    {
        var handler = new StubHandler((request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("api/v1/products/7", request.RequestUri!.PathAndQuery.TrimStart('/'));
            return Task.FromResult(JsonResponse("""{"id":7,"name":"Coffee","price":3.25,"stock":8}"""));
        });
        var service = new CatalogProductService(new HttpClient(handler)
        {
            BaseAddress = new Uri("https://catalog.example/")
        });

        var product = await service.GetByIdAsync(7, CancellationToken.None);

        Assert.NotNull(product);
        Assert.Equal(7, product.ProductId);
        Assert.Equal("Coffee", product.ProductName);
        Assert.Equal(3.25m, product.UnitPrice);
        Assert.Equal(8, product.AvailableStock);
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsNullForNotFound()
    {
        var service = CreateService(HttpStatusCode.NotFound, "");

        var product = await service.GetByIdAsync(7, CancellationToken.None);

        Assert.Null(product);
    }

    [Fact]
    public async Task GetByIdAsync_ThrowsForServerError()
    {
        var service = CreateService(HttpStatusCode.InternalServerError, "failure");

        await Assert.ThrowsAsync<HttpRequestException>(() => service.GetByIdAsync(7, CancellationToken.None));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"id\":0,\"name\":\"Coffee\",\"price\":3.25,\"stock\":8}")]
    [InlineData("{\"id\":7,\"name\":\" \",\"price\":3.25,\"stock\":8}")]
    [InlineData("{\"id\":7,\"name\":\"Coffee\",\"price\":0,\"stock\":8}")]
    [InlineData("{\"id\":7,\"name\":\"Coffee\",\"price\":3.25,\"stock\":-1}")]
    public async Task GetByIdAsync_RejectsMalformedOrInvalidProduct(string content)
    {
        var service = CreateService(HttpStatusCode.OK, content);

        await Assert.ThrowsAsync<InvalidDataException>(() => service.GetByIdAsync(7, CancellationToken.None));
    }

    [Fact]
    public async Task GetByIdAsync_PropagatesCancellationToken()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var handlerCalled = false;
        var handler = new StubHandler((_, token) =>
        {
            handlerCalled = true;
            token.ThrowIfCancellationRequested();
            return Task.FromResult(JsonResponse("""{"id":7,"name":"Coffee","price":3.25,"stock":8}"""));
        });
        var service = new CatalogProductService(new HttpClient(handler)
        {
            BaseAddress = new Uri("https://catalog.example/")
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.GetByIdAsync(7, cancellation.Token));
        Assert.True(handlerCalled);
    }

    private static CatalogProductService CreateService(HttpStatusCode statusCode, string content) =>
        new(new HttpClient(new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(content)
        })))
        {
            BaseAddress = new Uri("https://catalog.example/")
        });

    private static HttpResponseMessage JsonResponse(string content) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(content, System.Text.Encoding.UTF8, "application/json")
    };

    private sealed class StubHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => send(request, cancellationToken);
    }
}
