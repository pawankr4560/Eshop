using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace ApiGateway.IntegrationTests;

public sealed class GatewayApiTests
{
    [Fact]
    public async Task LiveHealthEndpointReturnsOk()
    {
        await using var host = await GatewayTestHost.StartAsync();

        using var response = await host.Client.GetAsync("/health/live", CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/basket/items")]
    [InlineData("/api/orders")]
    public async Task BasketAndOrderingRoutesRequireAuthentication(string path)
    {
        await using var host = await GatewayTestHost.StartAsync();

        using var response = await host.Client.GetAsync(path, CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task PublicRoutesAreForwardedWithoutAuthentication()
    {
        await using var host = await GatewayTestHost.StartAsync();
        var routes = new Dictionary<string, string>
        {
            ["/api/catalog/v1/products"] = "/api/v1/products",
            ["/api/auth/logout"] = "/api/auth/logout",
            ["/api/marketing/campaigns"] = "/api/marketing/campaigns",
            ["/api/locations/countries"] = "/api/locations/countries"
        };

        foreach (var (gatewayPath, downstreamPath) in routes)
        {
            using var response = await host.Client.GetAsync(gatewayPath, CancellationToken);
            var forwarded = await response.Content.ReadFromJsonAsync<DownstreamResponse>(CancellationToken);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.NotNull(forwarded);
            Assert.Equal(downstreamPath, forwarded.Path);
            Assert.Empty(forwarded.Authorization);
        }
    }

    [Fact]
    public async Task AngularCorsPreflightIsAllowedBeforeAuthentication()
    {
        await using var host = await GatewayTestHost.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/basket/items");
        request.Headers.Add("Origin", "http://localhost:4200");
        request.Headers.Add("Access-Control-Request-Method", "GET");
        request.Headers.Add("Access-Control-Request-Headers", "authorization,content-type,x-correlation-id");

        using var response = await host.Client.SendAsync(request, CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("http://localhost:4200", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Contains("GET", response.Headers.GetValues("Access-Control-Allow-Methods").Single());
        var allowedHeaders = response.Headers.GetValues("Access-Control-Allow-Headers").Single();
        Assert.Contains("authorization", allowedHeaders, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("content-type", allowedHeaders, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("x-correlation-id", allowedHeaders, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AuthenticationRouteReturns429AndRetryAfterWhenItsLimitIsExceeded()
    {
        await using var host = await GatewayTestHost.StartAsync(globalPermitLimit: 100, authenticationPermitLimit: 2);

        using var first = await host.Client.GetAsync("/api/auth/login", CancellationToken);
        using var second = await host.Client.GetAsync("/api/auth/login", CancellationToken);
        using var rejected = await host.Client.GetAsync("/api/auth/login", CancellationToken);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.True(rejected.Headers.TryGetValues("Retry-After", out var retryAfter));
        Assert.True(int.TryParse(retryAfter!.Single(), out var retryAfterSeconds));
        Assert.True(retryAfterSeconds > 0);
    }

    [Fact]
    public async Task HealthEndpointIsExcludedFromGlobalRateLimit()
    {
        await using var host = await GatewayTestHost.StartAsync(globalPermitLimit: 1, authenticationPermitLimit: 100);

        using var firstLimitedRequest = await host.Client.GetAsync("/api/catalog/v1/products", CancellationToken);
        using var rejectedRequest = await host.Client.GetAsync("/api/catalog/v1/products", CancellationToken);
        using var firstHealthRequest = await host.Client.GetAsync("/health/live", CancellationToken);
        using var secondHealthRequest = await host.Client.GetAsync("/health/live", CancellationToken);

        Assert.Equal(HttpStatusCode.OK, firstLimitedRequest.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, rejectedRequest.StatusCode);
        Assert.Equal(HttpStatusCode.OK, firstHealthRequest.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondHealthRequest.StatusCode);
    }

    [Fact]
    public async Task ValidJwtPassesProtectedRouteAndAuthorizationHeaderReachesDownstream()
    {
        await using var host = await GatewayTestHost.StartAsync();
        using var authenticatedClient = host.CreateAuthenticatedClient("gateway-test-user");

        using var response = await authenticatedClient.GetAsync("/api/basket/items", CancellationToken);
        var forwarded = await response.Content.ReadFromJsonAsync<DownstreamResponse>(CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(forwarded);
        Assert.Equal("/api/basket/items", forwarded.Path);
        Assert.StartsWith("Bearer ", forwarded.Authorization, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AuthenticationRateLimitIsPartitionedByValidatedUserIdentity()
    {
        await using var host = await GatewayTestHost.StartAsync(globalPermitLimit: 100, authenticationPermitLimit: 1);
        using var firstUser = host.CreateAuthenticatedClient("gateway-user-one");
        using var secondUser = host.CreateAuthenticatedClient("gateway-user-two");

        using var firstUserRequest = await firstUser.GetAsync("/api/auth/session", CancellationToken);
        using var secondUserRequest = await secondUser.GetAsync("/api/auth/session", CancellationToken);
        using var repeatedFirstUserRequest = await firstUser.GetAsync("/api/auth/session", CancellationToken);

        Assert.Equal(HttpStatusCode.OK, firstUserRequest.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondUserRequest.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, repeatedFirstUserRequest.StatusCode);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;
}
