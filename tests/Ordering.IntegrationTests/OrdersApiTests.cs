using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Ordering.Application.DTOs;
using Xunit;

namespace Ordering.IntegrationTests;

public sealed class OrdersApiTests
{
    [Fact]
    public async Task OrdersEndpoints_RejectUnauthenticatedRequests()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/orders", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CreateOrder_UsesJwtCustomerIdAndReturnsCreatedLocation()
    {
        using var factory = CreateFactory();
        using var client = CreateAuthenticatedClient(factory, "customer-authenticated");

        var response = await client.PostAsJsonAsync("/api/orders", CreateRequest(customerId: "attacker", items: [(1, 2)]),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        var order = await response.Content.ReadFromJsonAsync<OrderResponse>(TestContext.Current.CancellationToken);
        Assert.NotNull(order);
        Assert.Equal("customer-authenticated", order.CustomerId);
        Assert.Equal(6.5m, order.TotalAmount);
        Assert.Equal($"/api/orders/{order.OrderId}", response.Headers.Location!.AbsolutePath);
    }

    [Fact]
    public async Task GetOrders_ReturnsOnlyAuthenticatedCustomersOrders()
    {
        using var factory = CreateFactory();
        using var firstClient = CreateAuthenticatedClient(factory, "customer-first");
        using var secondClient = CreateAuthenticatedClient(factory, "customer-second");
        await CreateOrderAsync(firstClient);
        await CreateOrderAsync(secondClient);

        var response = await firstClient.GetAsync("/api/orders", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var orders = await response.Content.ReadFromJsonAsync<OrderResponse[]>(TestContext.Current.CancellationToken);
        Assert.NotNull(orders);
        Assert.Equal("customer-first", Assert.Single(orders).CustomerId);
    }

    [Fact]
    public async Task GetOrderById_ReturnsOwnedOrderAndHidesOtherCustomersOrder()
    {
        using var factory = CreateFactory();
        using var owner = CreateAuthenticatedClient(factory, "customer-owner");
        using var other = CreateAuthenticatedClient(factory, "customer-other");
        var createdOrder = await CreateOrderAsync(owner);

        var ownResponse = await owner.GetAsync($"/api/orders/{createdOrder.OrderId}", TestContext.Current.CancellationToken);
        var otherResponse = await other.GetAsync($"/api/orders/{createdOrder.OrderId}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, ownResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, otherResponse.StatusCode);
    }

    [Fact]
    public async Task CancelOrder_UpdatesOwnedOrder()
    {
        using var factory = CreateFactory();
        using var client = CreateAuthenticatedClient(factory, "customer-cancel");
        var createdOrder = await CreateOrderAsync(client);

        var response = await client.PutAsync($"/api/orders/{createdOrder.OrderId}/cancel", null,
            TestContext.Current.CancellationToken);
        var order = await response.Content.ReadFromJsonAsync<OrderResponse>(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(order);
        Assert.Equal(Ordering.Domain.Enums.OrderStatus.Cancelled, order.OrderStatus);
    }

    [Fact]
    public async Task CreateOrder_WithEmptyItems_ReturnsBadRequest()
    {
        using var factory = CreateFactory();
        using var client = CreateAuthenticatedClient(factory, "customer-invalid");

        var response = await client.PostAsJsonAsync("/api/orders", CreateRequest(items: []),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task CreateOrder_WithMissingProduct_ReturnsNotFound()
    {
        using var factory = CreateFactory();
        using var client = CreateAuthenticatedClient(factory, "customer-missing-product");

        var response = await client.PostAsJsonAsync("/api/orders", CreateRequest(items: [(99, 1)]),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task CreateOrder_WithInsufficientStock_ReturnsBadRequest()
    {
        using var factory = CreateFactory();
        using var client = CreateAuthenticatedClient(factory, "customer-stock");

        var response = await client.PostAsJsonAsync("/api/orders", CreateRequest(items: [(2, 2)]),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task HealthEndpoints_ReportLivenessAndSqliteReadiness()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var live = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);
        var ready = await client.GetAsync("/health/ready", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
    }

    [Fact]
    public async Task CorrelationId_IsReturnedAndPreserved()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Correlation-ID", "ordering-integration-123");

        using var response = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);

        Assert.Equal("ordering-integration-123", response.Headers.GetValues("X-Correlation-ID").Single());
    }

    [Fact]
    public async Task AuthenticatedTokenWithoutCustomerClaim_ReturnsUnauthorized()
    {
        using var factory = CreateFactory();
        using var client = CreateAuthenticatedClient(factory, null);

        var response = await client.GetAsync("/api/orders", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static OrderingApiFactory CreateFactory()
    {
        var factory = new OrderingApiFactory();
        using var client = factory.CreateClient();
        factory.EnsureDatabaseCreated();
        return factory;
    }

    private static HttpClient CreateAuthenticatedClient(OrderingApiFactory factory, string? customerId)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            OrderingApiTestTokens.Create(customerId));
        return client;
    }

    private static async Task<OrderResponse> CreateOrderAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/orders", CreateRequest(items: [(1, 2)]),
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderResponse>(TestContext.Current.CancellationToken))!;
    }

    private static object CreateRequest(
        string? customerId = null,
        params (int ProductId, int Quantity)[] items) => new
    {
        customerId,
        shippingAddress = new AddressRequest
        {
            FullName = "Customer",
            AddressLine = "123 Main Street",
            City = "City",
            State = "State",
            Country = "Country",
            PostalCode = "12345"
        },
        items = items.Select(item => new CreateOrderItemRequest
        {
            ProductId = item.ProductId,
            Quantity = item.Quantity
        }).ToArray()
    };
}
