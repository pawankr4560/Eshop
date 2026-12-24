using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Identity.Application.Models;
using Identity.Infrastructure.Options;
using Identity.Infrastructure.Services;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Identity.UnitTests.Services;

public class AccessTokenGeneratorTests
{
    private const string TestSigningKey = "identity-unit-test-signing-key-at-least-32-bytes";
    private const string IncorrectSigningKey = "another-unit-test-key-that-is-at-least-32-bytes";
    private static readonly TimeSpan TestLifetime = TimeSpan.FromMinutes(15);

    private static readonly UserAccount User = new()
    {
        Id = "user-456",
        Email = "jwt-test@example.com"
    };

    private static readonly string[] Roles = ["Customer", "Auditor"];

    [Fact]
    public async Task GenerateAccessTokenAsync_ReturnsValidJwt()
    {
        var result = await GenerateAsync();
        var token = ReadToken(result.Token);

        Assert.NotEmpty(result.Token);
        Assert.Equal(3, result.Token.Split('.').Length);
        Assert.Equal(SecurityAlgorithms.HmacSha256, token.Header.Alg);
    }

    [Fact]
    public async Task GenerateAccessTokenAsync_IncludesCorrectUserIdClaim()
    {
        var token = ReadToken((await GenerateAsync()).Token);

        Assert.Equal(User.Id, token.Claims.Single(claim => claim.Type == ClaimTypes.NameIdentifier).Value);
    }

    [Fact]
    public async Task GenerateAccessTokenAsync_IncludesCorrectEmailClaim()
    {
        var token = ReadToken((await GenerateAsync()).Token);

        Assert.Equal(User.Email, token.Claims.Single(claim => claim.Type == ClaimTypes.Email).Value);
    }

    [Fact]
    public async Task GenerateAccessTokenAsync_IncludesAllSuppliedRoleClaims()
    {
        var token = ReadToken((await GenerateAsync()).Token);
        var roleClaims = token.Claims
            .Where(claim => claim.Type == ClaimTypes.Role)
            .Select(claim => claim.Value)
            .ToArray();

        Assert.Equal(Roles.Order(), roleClaims.Order());
    }

    [Fact]
    public async Task GenerateAccessTokenAsync_IncludesUniqueJtiClaim()
    {
        var token = ReadToken((await GenerateAsync()).Token);
        var jti = token.Claims.Single(claim => claim.Type == JwtRegisteredClaimNames.Jti).Value;

        Assert.False(string.IsNullOrWhiteSpace(jti));
    }

    [Fact]
    public async Task GenerateAccessTokenAsync_SetsConfiguredIssuer()
    {
        var token = ReadToken((await GenerateAsync()).Token);

        Assert.Equal("identity-unit-test-issuer", token.Issuer);
    }

    [Fact]
    public async Task GenerateAccessTokenAsync_SetsConfiguredAudience()
    {
        var token = ReadToken((await GenerateAsync()).Token);

        Assert.Contains("identity-unit-test-audience", token.Audiences);
    }

    [Fact]
    public async Task GenerateAccessTokenAsync_UsesHmacSha256SigningAlgorithm()
    {
        var token = ReadToken((await GenerateAsync()).Token);

        Assert.Equal(SecurityAlgorithms.HmacSha256, token.Header.Alg);
    }

    [Fact]
    public async Task GenerateAccessTokenAsync_ExpirationMatchesConfiguredLifetime()
    {
        var startedAtUtc = DateTime.UtcNow;
        var result = await GenerateAsync();
        var finishedAtUtc = DateTime.UtcNow;
        var token = ReadToken(result.Token);
        var tokenExpiryTicks = token.ValidTo.Ticks / TimeSpan.TicksPerSecond;
        var resultExpiryTicks = result.ExpiresAtUtc.Ticks / TimeSpan.TicksPerSecond;

        Assert.Equal(tokenExpiryTicks, resultExpiryTicks);
        Assert.InRange(
            result.ExpiresAtUtc,
            startedAtUtc.Add(TestLifetime),
            finishedAtUtc.Add(TestLifetime));
    }

    [Fact]
    public async Task GenerateAccessTokenAsync_ReturnsUtcExpiry()
    {
        var result = await GenerateAsync();

        Assert.Equal(DateTimeKind.Utc, result.ExpiresAtUtc.Kind);
    }

    [Fact]
    public async Task GenerateAccessTokenAsync_GeneratesDifferentJtiValues()
    {
        var first = ReadToken((await GenerateAsync()).Token);
        var second = ReadToken((await GenerateAsync()).Token);
        var firstJti = first.Claims.Single(claim => claim.Type == JwtRegisteredClaimNames.Jti).Value;
        var secondJti = second.Claims.Single(claim => claim.Type == JwtRegisteredClaimNames.Jti).Value;

        Assert.NotEqual(firstJti, secondJti);
    }

    [Fact]
    public void Constructor_RejectsEmptyIssuer()
    {
        var options = CreateOptions();
        options.Issuer = string.Empty;

        Assert.Throws<InvalidOperationException>(() => CreateGenerator(options));
    }

    [Fact]
    public void Constructor_RejectsEmptyAudience()
    {
        var options = CreateOptions();
        options.Audience = string.Empty;

        Assert.Throws<InvalidOperationException>(() => CreateGenerator(options));
    }

    [Fact]
    public void Constructor_RejectsSigningKeyShorterThan32Utf8Bytes()
    {
        var options = CreateOptions();
        options.SigningKey = "short-test-key";

        Assert.Throws<InvalidOperationException>(() => CreateGenerator(options));
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    public void Constructor_RejectsZeroOrNegativeLifetime(long ticks)
    {
        var options = CreateOptions();
        options.AccessTokenLifetime = TimeSpan.FromTicks(ticks);

        Assert.Throws<InvalidOperationException>(() => CreateGenerator(options));
    }

    [Fact]
    public void Constructor_RejectsLifetimeExceedingMaximum()
    {
        var options = CreateOptions();
        options.AccessTokenLifetime = TimeSpan.FromDays(1).Add(TimeSpan.FromTicks(1));

        Assert.Throws<InvalidOperationException>(() => CreateGenerator(options));
    }

    [Fact]
    public async Task GeneratedToken_ValidatesWithCorrectSigningKey()
    {
        var result = await GenerateAsync();
        var handler = new JwtSecurityTokenHandler();

        var principal = handler.ValidateToken(
            result.Token,
            CreateValidationParameters(TestSigningKey),
            out var validatedToken);

        Assert.IsType<JwtSecurityToken>(validatedToken);
        Assert.Equal(User.Id, principal.FindFirst(ClaimTypes.NameIdentifier)?.Value);
    }

    [Fact]
    public async Task GeneratedToken_FailsValidationWithIncorrectSigningKey()
    {
        var result = await GenerateAsync();
        var handler = new JwtSecurityTokenHandler();

        Assert.ThrowsAny<SecurityTokenException>(() =>
            handler.ValidateToken(
                result.Token,
                CreateValidationParameters(IncorrectSigningKey),
                out _));
    }

    private static async Task<AccessTokenResult> GenerateAsync()
    {
        return await CreateGenerator().GenerateAccessTokenAsync(
            User,
            Roles,
            TestContext.Current.CancellationToken);
    }

    private static JwtSecurityToken ReadToken(string encodedToken)
    {
        return new JwtSecurityTokenHandler().ReadJwtToken(encodedToken);
    }

    private static AccessTokenGenerator CreateGenerator(JwtOptions? options = null)
    {
        return new AccessTokenGenerator(Options.Create(options ?? CreateOptions()));
    }

    private static JwtOptions CreateOptions()
    {
        return new JwtOptions
        {
            Issuer = "identity-unit-test-issuer",
            Audience = "identity-unit-test-audience",
            SigningKey = TestSigningKey,
            AccessTokenLifetime = TestLifetime
        };
    }

    private static TokenValidationParameters CreateValidationParameters(string signingKey)
    {
        return new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = "identity-unit-test-issuer",
            ValidateAudience = true,
            ValidAudience = "identity-unit-test-audience",
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            ValidateLifetime = true,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.Zero
        };
    }
}
