using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Locations.Application.DTOs;
using Xunit;

namespace Locations.IntegrationTests;

public sealed class LocationsApiTests
{
    [Fact]
    public async Task Countries_GetCreateAndChangeStatusEndpointsWorkForPublicAndAdmin()
    {
        using var factory = CreateFactory();
        using var anonymous = factory.CreateClient();
        using var admin = CreateAuthenticatedClient(factory, "Admin");

        var created = await CreateCountryAsync(admin, "India", "IN");
        var byId = await anonymous.GetAsync($"/api/locations/countries/{created.Id}", CancellationToken);
        var all = await anonymous.GetFromJsonAsync<IReadOnlyCollection<CountryResponse>>("/api/locations/countries", CancellationToken);

        Assert.Equal(HttpStatusCode.OK, byId.StatusCode);
        Assert.Equal(created.Id, (await byId.Content.ReadFromJsonAsync<CountryResponse>(CancellationToken))!.Id);
        Assert.Contains(all!, country => country.Id == created.Id);

        var deactivated = await admin.PutAsync($"/api/locations/countries/{created.Id}/deactivate", null, CancellationToken);
        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        Assert.False((await deactivated.Content.ReadFromJsonAsync<CountryResponse>(CancellationToken))!.IsActive);
        all = await anonymous.GetFromJsonAsync<IReadOnlyCollection<CountryResponse>>("/api/locations/countries", CancellationToken);
        Assert.DoesNotContain(all!, country => country.Id == created.Id);

        var activated = await admin.PutAsync($"/api/locations/countries/{created.Id}/activate", null, CancellationToken);
        Assert.Equal(HttpStatusCode.OK, activated.StatusCode);
        Assert.True((await activated.Content.ReadFromJsonAsync<CountryResponse>(CancellationToken))!.IsActive);
    }

    [Fact]
    public async Task States_GetCreateAndChangeStatusEndpointsWorkForPublicAndAdmin()
    {
        using var factory = CreateFactory();
        using var anonymous = factory.CreateClient();
        using var admin = CreateAuthenticatedClient(factory, "Admin");
        var country = await CreateCountryAsync(admin, "India", "IN");

        var created = await CreateStateAsync(admin, country.Id, "Karnataka", "KA");
        var byId = await anonymous.GetAsync($"/api/locations/states/{created.Id}", CancellationToken);
        var byCountry = await anonymous.GetFromJsonAsync<IReadOnlyCollection<StateResponse>>(
            $"/api/locations/countries/{country.Id}/states", CancellationToken);
        Assert.Equal(HttpStatusCode.OK, byId.StatusCode);
        Assert.Equal(created.Id, (await byId.Content.ReadFromJsonAsync<StateResponse>(CancellationToken))!.Id);
        Assert.Contains(byCountry!, state => state.Id == created.Id);

        var deactivated = await admin.PutAsync($"/api/locations/states/{created.Id}/deactivate", null, CancellationToken);
        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        Assert.False((await deactivated.Content.ReadFromJsonAsync<StateResponse>(CancellationToken))!.IsActive);
        byCountry = await anonymous.GetFromJsonAsync<IReadOnlyCollection<StateResponse>>(
            $"/api/locations/countries/{country.Id}/states", CancellationToken);
        Assert.DoesNotContain(byCountry!, state => state.Id == created.Id);

        var activated = await admin.PutAsync($"/api/locations/states/{created.Id}/activate", null, CancellationToken);
        Assert.Equal(HttpStatusCode.OK, activated.StatusCode);
        Assert.True((await activated.Content.ReadFromJsonAsync<StateResponse>(CancellationToken))!.IsActive);
    }

    [Fact]
    public async Task Cities_GetCreateAndChangeStatusEndpointsWorkForPublicAndAdmin()
    {
        using var factory = CreateFactory();
        using var anonymous = factory.CreateClient();
        using var admin = CreateAuthenticatedClient(factory, "Admin");
        var country = await CreateCountryAsync(admin, "India", "IN");
        var state = await CreateStateAsync(admin, country.Id, "Karnataka", "KA");

        var created = await CreateCityAsync(admin, state.Id, "Bengaluru");
        var byId = await anonymous.GetAsync($"/api/locations/cities/{created.Id}", CancellationToken);
        var byState = await anonymous.GetFromJsonAsync<IReadOnlyCollection<CityResponse>>(
            $"/api/locations/states/{state.Id}/cities", CancellationToken);
        Assert.Equal(HttpStatusCode.OK, byId.StatusCode);
        Assert.Equal(created.Id, (await byId.Content.ReadFromJsonAsync<CityResponse>(CancellationToken))!.Id);
        Assert.Contains(byState!, city => city.Id == created.Id);

        var deactivated = await admin.PutAsync($"/api/locations/cities/{created.Id}/deactivate", null, CancellationToken);
        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        Assert.False((await deactivated.Content.ReadFromJsonAsync<CityResponse>(CancellationToken))!.IsActive);
        byState = await anonymous.GetFromJsonAsync<IReadOnlyCollection<CityResponse>>(
            $"/api/locations/states/{state.Id}/cities", CancellationToken);
        Assert.DoesNotContain(byState!, city => city.Id == created.Id);

        var activated = await admin.PutAsync($"/api/locations/cities/{created.Id}/activate", null, CancellationToken);
        Assert.Equal(HttpStatusCode.OK, activated.StatusCode);
        Assert.True((await activated.Content.ReadFromJsonAsync<CityResponse>(CancellationToken))!.IsActive);
    }

    [Fact]
    public async Task AllWriteEndpointsRejectAnonymousAndNonAdminUsers()
    {
        using var factory = CreateFactory();
        using var anonymous = factory.CreateClient();
        using var customer = CreateAuthenticatedClient(factory, "Customer");
        var id = Guid.NewGuid();
        var postRequests = new (string Path, object Body)[]
        {
            ("/api/locations/countries", new { name = "India", iso2Code = "IN" }),
            ("/api/locations/states", new { countryId = id, name = "Karnataka", code = "KA" }),
            ("/api/locations/cities", new { stateId = id, name = "Bengaluru" })
        };
        var putPaths = new[]
        {
            $"/api/locations/countries/{id}/activate",
            $"/api/locations/countries/{id}/deactivate",
            $"/api/locations/states/{id}/activate",
            $"/api/locations/states/{id}/deactivate",
            $"/api/locations/cities/{id}/activate",
            $"/api/locations/cities/{id}/deactivate"
        };

        foreach (var (path, body) in postRequests)
        {
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await anonymous.PostAsJsonAsync(path, body, CancellationToken)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,
                (await customer.PostAsJsonAsync(path, body, CancellationToken)).StatusCode);
        }

        foreach (var path in putPaths)
        {
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await anonymous.PutAsync(path, null, CancellationToken)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,
                (await customer.PutAsync(path, null, CancellationToken)).StatusCode);
        }
    }

    [Fact]
    public async Task InvalidRequestsReturnBadRequest()
    {
        using var factory = CreateFactory();
        using var admin = CreateAuthenticatedClient(factory, "Admin");
        var country = await CreateCountryAsync(admin, "India", "IN");
        var state = await CreateStateAsync(admin, country.Id, "Karnataka", "KA");

        var invalidCountry = await admin.PostAsJsonAsync(
            "/api/locations/countries", new { name = " ", iso2Code = "I" }, CancellationToken);
        var invalidState = await admin.PostAsJsonAsync(
            "/api/locations/states", new { countryId = country.Id, name = "", code = "KA" }, CancellationToken);
        var invalidCity = await admin.PostAsJsonAsync(
            "/api/locations/cities", new { stateId = state.Id, name = " " }, CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, invalidCountry.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalidState.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalidCity.StatusCode);
    }

    [Fact]
    public async Task MissingLocationsAndInvalidParentReferencesReturnNotFound()
    {
        using var factory = CreateFactory();
        using var anonymous = factory.CreateClient();
        using var admin = CreateAuthenticatedClient(factory, "Admin");
        var id = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.NotFound,
            (await anonymous.GetAsync($"/api/locations/countries/{id}", CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await anonymous.GetAsync($"/api/locations/states/{id}", CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await anonymous.GetAsync($"/api/locations/cities/{id}", CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await anonymous.GetAsync($"/api/locations/countries/{id}/states", CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await anonymous.GetAsync($"/api/locations/states/{id}/cities", CancellationToken)).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.PostAsJsonAsync("/api/locations/states", new { countryId = id, name = "Nowhere" }, CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.PostAsJsonAsync("/api/locations/cities", new { stateId = id, name = "Nowhere" }, CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task HealthEndpointsAndCorrelationIdWork()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        using var live = await client.GetAsync("/health/live", CancellationToken);
        using var ready = await client.GetAsync("/health/ready", CancellationToken);

        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        Assert.True(live.Headers.TryGetValues("X-Correlation-ID", out var generatedValues));
        Assert.False(string.IsNullOrWhiteSpace(generatedValues!.Single()));

        const string suppliedId = "locations-integration-correlation";
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add("X-Correlation-ID", suppliedId);
        using var correlated = await client.SendAsync(request, CancellationToken);
        Assert.Equal(suppliedId, correlated.Headers.GetValues("X-Correlation-ID").Single());
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private static LocationsApiFactory CreateFactory()
    {
        var factory = new LocationsApiFactory();
        using var client = factory.CreateClient();
        factory.EnsureDatabaseCreated();
        return factory;
    }

    private static HttpClient CreateAuthenticatedClient(LocationsApiFactory factory, string role)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", LocationsApiTestTokens.Create(role));
        return client;
    }

    private static async Task<CountryResponse> CreateCountryAsync(HttpClient admin, string name, string iso2Code)
    {
        using var response = await admin.PostAsJsonAsync("/api/locations/countries", new CreateCountryRequest
        {
            Name = name,
            ISO2Code = iso2Code
        }, CancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        var country = (await response.Content.ReadFromJsonAsync<CountryResponse>(CancellationToken))!;
        using var get = await admin.GetAsync(response.Headers.Location, CancellationToken);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        return country;
    }

    private static async Task<StateResponse> CreateStateAsync(HttpClient admin, Guid countryId, string name, string? code)
    {
        using var response = await admin.PostAsJsonAsync("/api/locations/states", new CreateStateRequest
        {
            CountryId = countryId,
            Name = name,
            Code = code
        }, CancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        var state = (await response.Content.ReadFromJsonAsync<StateResponse>(CancellationToken))!;
        using var get = await admin.GetAsync(response.Headers.Location, CancellationToken);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        return state;
    }

    private static async Task<CityResponse> CreateCityAsync(HttpClient admin, Guid stateId, string name)
    {
        using var response = await admin.PostAsJsonAsync("/api/locations/cities", new CreateCityRequest
        {
            StateId = stateId,
            Name = name
        }, CancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        var city = (await response.Content.ReadFromJsonAsync<CityResponse>(CancellationToken))!;
        using var get = await admin.GetAsync(response.Headers.Location, CancellationToken);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        return city;
    }
}
