using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Marketing.API.Controllers;
using Marketing.Application.DTOs;
using Marketing.Domain.Enums;
using Xunit;

namespace Marketing.IntegrationTests;

public sealed class MarketingApiTests
{
    [Fact]
    public async Task CampaignReadsArePublicAndCreationRequiresAdmin()
    {
        using var factory = CreateFactory();
        using var anonymousClient = factory.CreateClient();
        using var customerClient = CreateAuthenticatedClient(factory, "Customer");
        using var adminClient = CreateAuthenticatedClient(factory, "Admin");

        var anonymousCreate = await anonymousClient.PostAsJsonAsync(
            "/api/marketing/campaigns", CreateCampaignRequest(), TestContext.Current.CancellationToken);
        var customerCreate = await customerClient.PostAsJsonAsync(
            "/api/marketing/campaigns", CreateCampaignRequest(), TestContext.Current.CancellationToken);
        var created = await adminClient.PostAsJsonAsync(
            "/api/marketing/campaigns", CreateCampaignRequest(), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymousCreate.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, customerCreate.StatusCode);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var campaign = await created.Content.ReadFromJsonAsync<CampaignResponse>(TestContext.Current.CancellationToken);
        Assert.NotNull(campaign);

        var publicGet = await anonymousClient.GetAsync(
            $"/api/marketing/campaigns/{campaign.Id}", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, publicGet.StatusCode);
        var getAll = await anonymousClient.GetAsync("/api/marketing/campaigns", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, getAll.StatusCode);
    }

    [Fact]
    public async Task AdminCanActivateCampaignAndCreateCoupon_UsageCountsAreNotExposed()
    {
        using var factory = CreateFactory();
        using var adminClient = CreateAuthenticatedClient(factory, "Admin");
        var campaign = await CreateActiveCampaignAsync(adminClient);

        var response = await adminClient.PostAsJsonAsync("/api/marketing/coupons", new CreateCouponRequest
        {
            Code = "spring-10",
            CampaignId = campaign.Id,
            ExpiryDateUtc = DateTime.UtcNow.AddDays(1),
            MaximumUsageCount = 2
        }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        var coupon = await response.Content.ReadFromJsonAsync<CouponPublicResponse>(TestContext.Current.CancellationToken);
        Assert.NotNull(coupon);
        Assert.Equal("SPRING-10", coupon.Code);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("UsageCount", body, StringComparison.OrdinalIgnoreCase);

        using var publicClient = factory.CreateClient();
        var publicRead = await publicClient.GetAsync(
            "/api/marketing/coupons/SPRING-10", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, publicRead.StatusCode);
    }

    [Fact]
    public async Task AuthenticatedCustomerCanApplyCoupon()
    {
        using var factory = CreateFactory();
        using var adminClient = CreateAuthenticatedClient(factory, "Admin");
        using var customerClient = CreateAuthenticatedClient(factory, "Customer");
        var campaign = await CreateActiveCampaignAsync(adminClient, minimumOrderAmount: 50m);
        await CreateCouponAsync(adminClient, campaign.Id, "SAVE10", maximumUses: 2);

        var response = await customerClient.PostAsJsonAsync("/api/marketing/coupons/apply", new ApplyCouponRequest
        {
            CouponCode = "save10",
            OrderAmount = 100m
        }, TestContext.Current.CancellationToken);
        var result = await response.Content.ReadFromJsonAsync<ApplyCouponResponse>(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(result);
        Assert.Equal(100m, result.OriginalOrderAmount);
        Assert.Equal(10m, result.DiscountAmount);
        Assert.Equal(90m, result.FinalPayableAmount);
    }

    [Fact]
    public async Task CouponApplyRequiresAuthenticationAndReturnsNotFoundForUnknownCode()
    {
        using var factory = CreateFactory();
        using var anonymousClient = factory.CreateClient();
        using var customerClient = CreateAuthenticatedClient(factory, "Customer");
        var request = new ApplyCouponRequest { CouponCode = "missing", OrderAmount = 100m };

        var unauthorized = await anonymousClient.PostAsJsonAsync(
            "/api/marketing/coupons/apply", request, TestContext.Current.CancellationToken);
        var missing = await customerClient.PostAsJsonAsync(
            "/api/marketing/coupons/apply", request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("application/problem+json", missing.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task InvalidExpiredAndExhaustedCouponsReturnBadRequest()
    {
        using var factory = CreateFactory();
        using var adminClient = CreateAuthenticatedClient(factory, "Admin");
        using var customerClient = CreateAuthenticatedClient(factory, "Customer");
        var campaign = await CreateActiveCampaignAsync(adminClient, minimumOrderAmount: 50m);
        await CreateCouponAsync(adminClient, campaign.Id, "ONCE", maximumUses: 1);
        await CreateCouponAsync(adminClient, campaign.Id, "LOWMIN", maximumUses: 2);
        await factory.SeedExpiredCouponAsync(campaign.Id, "EXPIRED");

        var firstApply = await ApplyAsync(customerClient, "ONCE", 100m);
        var repeatedApply = await ApplyAsync(customerClient, "ONCE", 100m);
        var expiredApply = await ApplyAsync(customerClient, "EXPIRED", 100m);
        var belowMinimumApply = await ApplyAsync(customerClient, "LOWMIN", 10m);

        Assert.Equal(HttpStatusCode.OK, firstApply.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, repeatedApply.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, expiredApply.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, belowMinimumApply.StatusCode);
    }

    [Fact]
    public async Task CampaignActivationRequiresAdmin()
    {
        using var factory = CreateFactory();
        using var customerClient = CreateAuthenticatedClient(factory, "Customer");
        using var adminClient = CreateAuthenticatedClient(factory, "Admin");
        var campaign = await CreateCampaignAsync(adminClient);

        var forbidden = await customerClient.PutAsync(
            $"/api/marketing/campaigns/{campaign.Id}/activate", null, TestContext.Current.CancellationToken);
        var activated = await adminClient.PutAsync(
            $"/api/marketing/campaigns/{campaign.Id}/activate", null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.OK, activated.StatusCode);
    }

    [Fact]
    public async Task HealthEndpointsAndCorrelationIdWork()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Correlation-ID", "marketing-correlation-123");

        using var live = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);
        using var ready = await client.GetAsync("/health/ready", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        Assert.Equal("marketing-correlation-123", live.Headers.GetValues("X-Correlation-ID").Single());
    }

    private static MarketingApiFactory CreateFactory()
    {
        var factory = new MarketingApiFactory();
        using var client = factory.CreateClient();
        factory.EnsureDatabaseCreated();
        return factory;
    }

    private static HttpClient CreateAuthenticatedClient(MarketingApiFactory factory, string? role)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", MarketingApiTestTokens.Create(role));
        return client;
    }

    private static async Task<CampaignResponse> CreateActiveCampaignAsync(
        HttpClient adminClient,
        decimal minimumOrderAmount = 0m)
    {
        var response = await adminClient.PostAsJsonAsync(
            "/api/marketing/campaigns", CreateCampaignRequest(minimumOrderAmount), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var campaign = (await response.Content.ReadFromJsonAsync<CampaignResponse>(TestContext.Current.CancellationToken))!;
        var activation = await adminClient.PutAsync(
            $"/api/marketing/campaigns/{campaign.Id}/activate", null, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, activation.StatusCode);
        return (await activation.Content.ReadFromJsonAsync<CampaignResponse>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<CampaignResponse> CreateCampaignAsync(HttpClient adminClient)
    {
        var response = await adminClient.PostAsJsonAsync(
            "/api/marketing/campaigns", CreateCampaignRequest(), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CampaignResponse>(TestContext.Current.CancellationToken))!;
    }

    private static async Task CreateCouponAsync(
        HttpClient adminClient,
        Guid campaignId,
        string code,
        int maximumUses)
    {
        var response = await adminClient.PostAsJsonAsync("/api/marketing/coupons", new CreateCouponRequest
        {
            Code = code,
            CampaignId = campaignId,
            ExpiryDateUtc = DateTime.UtcNow.AddDays(1),
            MaximumUsageCount = maximumUses
        }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static Task<HttpResponseMessage> ApplyAsync(HttpClient client, string code, decimal amount) =>
        client.PostAsJsonAsync("/api/marketing/coupons/apply", new ApplyCouponRequest
        {
            CouponCode = code,
            OrderAmount = amount
        }, TestContext.Current.CancellationToken);

    private static CreateCampaignRequest CreateCampaignRequest(decimal minimumOrderAmount = 0m) => new()
    {
        Name = "API campaign",
        Description = "Created in integration test",
        StartDateUtc = DateTime.UtcNow.AddHours(-1),
        EndDateUtc = DateTime.UtcNow.AddDays(1),
        Discounts =
        [
            new CreateDiscountRequest
            {
                DiscountType = DiscountType.FixedAmount,
                Value = 10m,
                MinimumOrderAmount = minimumOrderAmount,
                IsActive = true
            }
        ]
    };
}
