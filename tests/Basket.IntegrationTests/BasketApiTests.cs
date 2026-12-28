using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Basket.Application.DTOs;
using Xunit;

namespace Basket.IntegrationTests;

public sealed class BasketApiTests
{
    [Fact]
    public async Task BasketEndpoints_RejectUnauthenticatedRequests()
    {
        using var factory = new BasketApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/basket", TestContext.Current.CancellationToken);

        Assert.True(
            response.StatusCode == HttpStatusCode.Unauthorized,
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task GetBasket_UsesAuthenticatedCustomerIdAndReturnsEmptyBasket()
    {
        using var factory = new BasketApiFactory();
        using var client = CreateAuthenticatedClient(factory, "customer-alpha");

        var response = await client.GetAsync("/api/basket", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var basket = await response.Content.ReadFromJsonAsync<BasketResponse>(
            TestContext.Current.CancellationToken);
        Assert.NotNull(basket);
        Assert.Equal("customer-alpha", basket.CustomerId);
        Assert.Empty(basket.Items);
    }

    [Fact]
    public async Task Customer_CanAddUpdateRemoveAndClearBasketItems()
    {
        using var factory = new BasketApiFactory();
        using var client = CreateAuthenticatedClient(factory, "customer-operations");

        var addResponse = await client.PostAsJsonAsync(
            "/api/basket/items",
            new AddBasketItemRequest { ProductId = 1, Quantity = 2 },
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, addResponse.StatusCode);
        var addedBasket = await addResponse.Content.ReadFromJsonAsync<BasketResponse>(
            TestContext.Current.CancellationToken);
        Assert.NotNull(addedBasket);
        Assert.Equal(2, Assert.Single(addedBasket.Items).Quantity);

        var updateResponse = await client.PutAsJsonAsync(
            "/api/basket/items/1",
            new UpdateBasketItemRequest { Quantity = 5 },
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        var updatedBasket = await updateResponse.Content.ReadFromJsonAsync<BasketResponse>(
            TestContext.Current.CancellationToken);
        Assert.NotNull(updatedBasket);
        Assert.Equal(5, Assert.Single(updatedBasket.Items).Quantity);

        var removeResponse = await client.DeleteAsync(
            "/api/basket/items/1",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, removeResponse.StatusCode);
        var removedBasket = await removeResponse.Content.ReadFromJsonAsync<BasketResponse>(
            TestContext.Current.CancellationToken);
        Assert.NotNull(removedBasket);
        Assert.Empty(removedBasket.Items);

        var addAgainResponse = await client.PostAsJsonAsync(
            "/api/basket/items",
            new AddBasketItemRequest { ProductId = 1, Quantity = 1 },
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, addAgainResponse.StatusCode);

        var clearResponse = await client.DeleteAsync("/api/basket", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, clearResponse.StatusCode);

        var getAfterClear = await client.GetAsync("/api/basket", TestContext.Current.CancellationToken);
        var clearedBasket = await getAfterClear.Content.ReadFromJsonAsync<BasketResponse>(
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, getAfterClear.StatusCode);
        Assert.NotNull(clearedBasket);
        Assert.Empty(clearedBasket.Items);
    }

    [Fact]
    public async Task Customers_CannotReadEachOthersBaskets()
    {
        using var factory = new BasketApiFactory();
        using var firstCustomer = CreateAuthenticatedClient(factory, "customer-first");
        using var secondCustomer = CreateAuthenticatedClient(factory, "customer-second");

        var addResponse = await firstCustomer.PostAsJsonAsync(
            "/api/basket/items",
            new AddBasketItemRequest { ProductId = 1, Quantity = 2 },
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, addResponse.StatusCode);

        var secondResponse = await secondCustomer.GetAsync(
            "/api/basket",
            TestContext.Current.CancellationToken);
        var secondBasket = await secondResponse.Content.ReadFromJsonAsync<BasketResponse>(
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        Assert.NotNull(secondBasket);
        Assert.Equal("customer-second", secondBasket.CustomerId);
        Assert.Empty(secondBasket.Items);

        var firstResponse = await firstCustomer.GetAsync(
            "/api/basket",
            TestContext.Current.CancellationToken);
        var firstBasket = await firstResponse.Content.ReadFromJsonAsync<BasketResponse>(
            TestContext.Current.CancellationToken);
        Assert.NotNull(firstBasket);
        Assert.Equal("customer-first", firstBasket.CustomerId);
        Assert.Single(firstBasket.Items);
    }

    [Fact]
    public async Task AuthenticatedTokenWithoutCustomerIdClaim_IsRejected()
    {
        using var factory = new BasketApiFactory();
        using var client = CreateAuthenticatedClient(factory, customerId: null);

        var response = await client.GetAsync("/api/basket", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task AddItem_WithInvalidRequestData_ReturnsBadRequest()
    {
        using var factory = new BasketApiFactory();
        using var client = CreateAuthenticatedClient(factory, "customer-validation");

        var response = await client.PostAsJsonAsync(
            "/api/basket/items",
            new AddBasketItemRequest { ProductId = 0, Quantity = 0 },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task AddItem_WhenProductDoesNotExist_ReturnsNotFoundProblemDetails()
    {
        using var factory = new BasketApiFactory();
        using var client = CreateAuthenticatedClient(factory, "customer-no-product");

        var response = await client.PostAsJsonAsync(
            "/api/basket/items",
            new AddBasketItemRequest { ProductId = 99, Quantity = 1 },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task AddItem_WhenProductIsUnavailable_ReturnsBadRequestProblemDetails()
    {
        using var factory = new BasketApiFactory();
        using var client = CreateAuthenticatedClient(factory, "customer-unavailable");

        var response = await client.PostAsJsonAsync(
            "/api/basket/items",
            new AddBasketItemRequest { ProductId = 2, Quantity = 1 },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    private static HttpClient CreateAuthenticatedClient(BasketApiFactory factory, string? customerId)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BasketApiTestTokens.Create(customerId));
        return client;
    }
}
