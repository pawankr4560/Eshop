using System.Net;
using System.Net.Http.Json;
using Identity.Application.DTOs;
using Identity.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Identity.IntegrationTests;

public sealed class AuthApiTests
{
    private const string Email = "customer@example.test";
    private const string Password = "StrongPassword123!";

    [Fact]
    public async Task Register_CreatesCustomerAndSeedsRequiredRoles()
    {
        using var factory = new IdentityApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest { Email = Email, Password = Password },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(
            TestContext.Current.CancellationToken);
        Assert.NotNull(auth);
        Assert.False(string.IsNullOrWhiteSpace(auth.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(auth.RefreshToken));
        Assert.Equal("Bearer", auth.TokenType);

        using var scope = factory.Services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        Assert.True(await roleManager.RoleExistsAsync("Admin"));
        Assert.True(await roleManager.RoleExistsAsync("Customer"));
    }

    [Fact]
    public async Task Register_DuplicateEmailReturnsConflict()
    {
        using var factory = new IdentityApiFactory();
        using var client = factory.CreateClient();
        await RegisterAsync(client, Email);

        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest { Email = Email, Password = Password },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Login_WithValidCredentialsReturnsTokens()
    {
        using var factory = new IdentityApiFactory();
        using var client = factory.CreateClient();
        await RegisterAsync(client, Email);

        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest { Email = Email, Password = Password },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(
            TestContext.Current.CancellationToken);
        Assert.NotNull(auth);
        Assert.False(string.IsNullOrWhiteSpace(auth.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(auth.RefreshToken));
    }

    [Fact]
    public async Task Login_WithInvalidCredentialsReturnsUnauthorized()
    {
        using var factory = new IdentityApiFactory();
        using var client = factory.CreateClient();
        await RegisterAsync(client, Email);

        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest { Email = Email, Password = "incorrect-password" },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Register_WithInvalidInputReturnsBadRequest()
    {
        using var factory = new IdentityApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest { Email = "not-an-email", Password = Password },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_WithValidTokenRotatesAndReturnsNewTokens()
    {
        using var factory = new IdentityApiFactory();
        using var client = factory.CreateClient();
        var original = await RegisterAsync(client, Email);

        var response = await client.PostAsJsonAsync(
            "/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = original.RefreshToken },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var refreshed = await response.Content.ReadFromJsonAsync<AuthResponse>(
            TestContext.Current.CancellationToken);
        Assert.NotNull(refreshed);
        Assert.False(string.IsNullOrWhiteSpace(refreshed.AccessToken));
        Assert.NotEqual(original.RefreshToken, refreshed.RefreshToken);
    }

    [Fact]
    public async Task Refresh_ReusingOldTokenAfterRotationReturnsUnauthorized()
    {
        using var factory = new IdentityApiFactory();
        using var client = factory.CreateClient();
        var original = await RegisterAsync(client, Email);
        var rotation = await client.PostAsJsonAsync(
            "/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = original.RefreshToken },
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, rotation.StatusCode);

        var replay = await client.PostAsJsonAsync(
            "/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = original.RefreshToken },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
    }

    [Fact]
    public async Task Refresh_ReplacementTokenCanBeRotatedAgain()
    {
        using var factory = new IdentityApiFactory();
        using var client = factory.CreateClient();
        var original = await RegisterAsync(client, Email);
        using var firstResponse = await client.PostAsJsonAsync(
            "/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = original.RefreshToken },
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        var firstRotation = await firstResponse.Content.ReadFromJsonAsync<AuthResponse>(
            TestContext.Current.CancellationToken);
        Assert.NotNull(firstRotation);

        using var secondResponse = await client.PostAsJsonAsync(
            "/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = firstRotation.RefreshToken },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        var secondRotation = await secondResponse.Content.ReadFromJsonAsync<AuthResponse>(
            TestContext.Current.CancellationToken);
        Assert.NotNull(secondRotation);
        Assert.NotEqual(firstRotation.RefreshToken, secondRotation.RefreshToken);
    }

    [Fact]
    public async Task Logout_RevokesRefreshToken()
    {
        using var factory = new IdentityApiFactory();
        using var client = factory.CreateClient();
        var original = await RegisterAsync(client, Email);

        var logout = await client.PostAsJsonAsync(
            "/api/auth/logout",
            new RefreshTokenRequest { RefreshToken = original.RefreshToken },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
    }

    [Fact]
    public async Task Logout_ReusingRevokedTokenReturnsUnauthorized()
    {
        using var factory = new IdentityApiFactory();
        using var client = factory.CreateClient();
        var original = await RegisterAsync(client, Email);
        using var firstLogout = await client.PostAsJsonAsync(
            "/api/auth/logout",
            new RefreshTokenRequest { RefreshToken = original.RefreshToken },
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, firstLogout.StatusCode);

        using var repeatedLogout = await client.PostAsJsonAsync(
            "/api/auth/logout",
            new RefreshTokenRequest { RefreshToken = original.RefreshToken },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, repeatedLogout.StatusCode);
    }

    [Theory]
    [InlineData("not-a-valid-refresh-token")]
    [InlineData("unknown-refresh-token-value")]
    public async Task Logout_WithInvalidOrUnknownTokenReturnsUnauthorized(string token)
    {
        using var factory = new IdentityApiFactory();
        using var client = factory.CreateClient();

        using var logout = await client.PostAsJsonAsync(
            "/api/auth/logout",
            new RefreshTokenRequest { RefreshToken = token },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, logout.StatusCode);
    }

    [Fact]
    public async Task Refresh_AfterLogoutReturnsUnauthorized()
    {
        using var factory = new IdentityApiFactory();
        using var client = factory.CreateClient();
        var original = await RegisterAsync(client, Email);
        var logout = await client.PostAsJsonAsync(
            "/api/auth/logout",
            new RefreshTokenRequest { RefreshToken = original.RefreshToken },
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        var response = await client.PostAsJsonAsync(
            "/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = original.RefreshToken },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("not-a-valid-refresh-token")]
    [InlineData("unknown-refresh-token-value")]
    public async Task Refresh_WithInvalidOrUnknownTokenReturnsUnauthorized(string token)
    {
        using var factory = new IdentityApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = token },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<AuthResponse> RegisterAsync(HttpClient client, string email)
    {
        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest { Email = email, Password = Password },
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(
            TestContext.Current.CancellationToken);
        Assert.NotNull(auth);
        return auth;
    }
}
