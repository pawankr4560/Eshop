using System.Security.Cryptography;
using System.Text;
using Identity.Infrastructure.Options;
using Identity.Infrastructure.Services;
using Microsoft.Extensions.Options;
using Xunit;

namespace Identity.UnitTests.Services;

public class RefreshTokenServiceTests
{
    [Fact]
    public async Task GenerateAsync_ReturnsNonEmptyPlaintextToken()
    {
        var result = await CreateService(TimeSpan.FromMinutes(20)).GenerateAsync(
            TestContext.Current.CancellationToken);

        Assert.False(string.IsNullOrWhiteSpace(result.PlainTextToken));
    }

    [Fact]
    public async Task GenerateAsync_ReturnsBase64UrlToken()
    {
        var result = await CreateService(TimeSpan.FromMinutes(20)).GenerateAsync(
            TestContext.Current.CancellationToken);

        Assert.Matches("^[A-Za-z0-9_-]+$", result.PlainTextToken);
        Assert.DoesNotContain("=", result.PlainTextToken);
    }

    [Fact]
    public async Task GenerateAsync_TokenDecodesToAtLeast64RandomBytes()
    {
        var result = await CreateService(TimeSpan.FromMinutes(20)).GenerateAsync(
            TestContext.Current.CancellationToken);

        var decodedToken = DecodeBase64Url(result.PlainTextToken);

        Assert.True(decodedToken.Length >= 64);
    }

    [Fact]
    public async Task GenerateAsync_Returns64CharacterSha256HexadecimalHash()
    {
        var result = await CreateService(TimeSpan.FromMinutes(20)).GenerateAsync(
            TestContext.Current.CancellationToken);

        Assert.Equal(64, result.TokenHash.Length);
        Assert.Matches("^[A-Fa-f0-9]{64}$", result.TokenHash);
    }

    [Fact]
    public async Task GenerateAsync_HashMatchesSha256OfPlaintextToken()
    {
        var result = await CreateService(TimeSpan.FromMinutes(20)).GenerateAsync(
            TestContext.Current.CancellationToken);
        var expectedHash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(result.PlainTextToken)));

        Assert.Equal(expectedHash, result.TokenHash);
    }

    [Fact]
    public async Task GenerateAsync_UsesConfiguredLifetimeForExpiry()
    {
        var lifetime = TimeSpan.FromMinutes(20);
        var startedAtUtc = DateTime.UtcNow;
        var result = await CreateService(lifetime).GenerateAsync(
            TestContext.Current.CancellationToken);
        var finishedAtUtc = DateTime.UtcNow;

        Assert.Equal(DateTimeKind.Utc, result.ExpiresAtUtc.Kind);
        Assert.InRange(
            result.ExpiresAtUtc,
            startedAtUtc.Add(lifetime),
            finishedAtUtc.Add(lifetime));
    }

    [Fact]
    public async Task GenerateAsync_ReturnsDifferentTokensForMultipleCalls()
    {
        var service = CreateService(TimeSpan.FromMinutes(20));

        var first = await service.GenerateAsync(TestContext.Current.CancellationToken);
        var second = await service.GenerateAsync(TestContext.Current.CancellationToken);

        Assert.NotEqual(first.PlainTextToken, second.PlainTextToken);
        Assert.NotEqual(first.TokenHash, second.TokenHash);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    [InlineData(long.MaxValue)]
    public void Constructor_RejectsInvalidLifetime(long ticks)
    {
        var options = Options.Create(new RefreshTokenOptions
        {
            Lifetime = TimeSpan.FromTicks(ticks)
        });

        Assert.Throws<InvalidOperationException>(() => new RefreshTokenService(options));
    }

    private static RefreshTokenService CreateService(TimeSpan lifetime)
    {
        var options = Options.Create(new RefreshTokenOptions { Lifetime = lifetime });
        return new RefreshTokenService(options);
    }

    private static byte[] DecodeBase64Url(string token)
    {
        var base64 = token.Replace('-', '+').Replace('_', '/');
        base64 += new string('=', (4 - base64.Length % 4) % 4);
        return Convert.FromBase64String(base64);
    }
}
