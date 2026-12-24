using Identity.Domain.Entities;
using Xunit;

namespace Identity.UnitTests.Entities;

public class RefreshTokenTests
{
    private static readonly DateTime CreatedAtUtc =
        new(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static readonly DateTime ExpiresAtUtc =
        new(2030, 2, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Constructor_CreatesValidRefreshToken()
    {
        var token = CreateToken();

        Assert.NotEqual(Guid.Empty, token.Id);
        Assert.Equal("user-123", token.UserId);
        Assert.Equal("token-hash", token.TokenHash);
        Assert.Equal(ExpiresAtUtc, token.ExpiresAtUtc);
        Assert.Equal(CreatedAtUtc, token.CreatedAtUtc);
        Assert.Null(token.RevokedAtUtc);
        Assert.Null(token.ReplacedByTokenHash);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_RejectsMissingOrEmptyUserId(string? userId)
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            new RefreshToken(userId!, "token-hash", ExpiresAtUtc, CreatedAtUtc));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_RejectsMissingOrEmptyTokenHash(string? tokenHash)
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            new RefreshToken("user-123", tokenHash!, ExpiresAtUtc, CreatedAtUtc));
    }

    [Theory]
    [InlineData(DateTimeKind.Unspecified)]
    [InlineData(DateTimeKind.Local)]
    public void Constructor_RejectsNonUtcExpiryTimestamp(DateTimeKind kind)
    {
        var expiresAt = new DateTime(2030, 2, 1, 0, 0, 0, kind);

        Assert.Throws<ArgumentException>(() =>
            new RefreshToken("user-123", "token-hash", expiresAt, CreatedAtUtc));
    }

    [Theory]
    [InlineData(DateTimeKind.Unspecified)]
    [InlineData(DateTimeKind.Local)]
    public void Constructor_RejectsNonUtcCreationTimestamp(DateTimeKind kind)
    {
        var createdAt = new DateTime(2030, 1, 1, 0, 0, 0, kind);

        Assert.Throws<ArgumentException>(() =>
            new RefreshToken("user-123", "token-hash", ExpiresAtUtc, createdAt));
    }

    [Fact]
    public void Constructor_RejectsExpiryEarlierThanCreationTime()
    {
        var expiresAt = new DateTime(2029, 12, 31, 23, 59, 59, DateTimeKind.Utc);

        Assert.Throws<ArgumentException>(() =>
            new RefreshToken("user-123", "token-hash", expiresAt, CreatedAtUtc));
    }

    [Fact]
    public void IsActive_ReturnsTrueForUnexpiredNonRevokedToken()
    {
        var token = CreateToken();
        var now = new DateTime(2030, 1, 15, 0, 0, 0, DateTimeKind.Utc);

        Assert.True(token.IsActive(now));
    }

    [Fact]
    public void IsActive_ReturnsFalseWhenExpired()
    {
        var token = CreateToken();
        var now = new DateTime(2030, 2, 2, 0, 0, 0, DateTimeKind.Utc);

        Assert.False(token.IsActive(now));
    }

    [Fact]
    public void IsActive_ReturnsFalseWhenRevoked()
    {
        var token = CreateToken();
        var revokedAt = new DateTime(2030, 1, 15, 0, 0, 0, DateTimeKind.Utc);
        token.Revoke(revokedAt, replacedByTokenHash: null);

        Assert.False(token.IsActive(revokedAt));
    }

    [Fact]
    public void IsActive_ReturnsFalseAtExactExpiryBoundary()
    {
        var token = CreateToken();

        Assert.False(token.IsActive(ExpiresAtUtc));
    }

    [Fact]
    public void IsActive_ThrowsForNonUtcCurrentTimestamp()
    {
        var token = CreateToken();
        var now = new DateTime(2030, 1, 15, 0, 0, 0, DateTimeKind.Unspecified);

        Assert.Throws<ArgumentException>(() => token.IsActive(now));
    }

    [Fact]
    public void Revoke_RecordsRevocationTimestamp()
    {
        var token = CreateToken();
        var revokedAt = new DateTime(2030, 1, 15, 0, 0, 0, DateTimeKind.Utc);

        token.Revoke(revokedAt, replacedByTokenHash: null);

        Assert.Equal(revokedAt, token.RevokedAtUtc);
    }

    [Fact]
    public void Revoke_RecordsReplacementTokenHash()
    {
        var token = CreateToken();
        var revokedAt = new DateTime(2030, 1, 15, 0, 0, 0, DateTimeKind.Utc);

        token.Revoke(revokedAt, "replacement-hash");

        Assert.Equal("replacement-hash", token.ReplacedByTokenHash);
    }

    [Fact]
    public void Revoke_AllowsRevocationWithoutReplacementToken()
    {
        var token = CreateToken();
        var revokedAt = new DateTime(2030, 1, 15, 0, 0, 0, DateTimeKind.Utc);

        token.Revoke(revokedAt, replacedByTokenHash: null);

        Assert.Equal(revokedAt, token.RevokedAtUtc);
        Assert.Null(token.ReplacedByTokenHash);
    }

    [Fact]
    public void Revoke_RejectsDoubleRevocation()
    {
        var token = CreateToken();
        var firstRevocation = new DateTime(2030, 1, 15, 0, 0, 0, DateTimeKind.Utc);
        var secondRevocation = new DateTime(2030, 1, 16, 0, 0, 0, DateTimeKind.Utc);
        token.Revoke(firstRevocation, replacedByTokenHash: null);

        Assert.Throws<InvalidOperationException>(() =>
            token.Revoke(secondRevocation, replacedByTokenHash: null));
    }

    [Theory]
    [InlineData(DateTimeKind.Unspecified)]
    [InlineData(DateTimeKind.Local)]
    public void Revoke_RejectsNonUtcTimestamp(DateTimeKind kind)
    {
        var token = CreateToken();
        var revokedAt = new DateTime(2030, 1, 15, 0, 0, 0, kind);

        Assert.Throws<ArgumentException>(() =>
            token.Revoke(revokedAt, replacedByTokenHash: null));
    }

    [Fact]
    public void Revoke_ThrowsForBlankReplacementHash()
    {
        var token = CreateToken();
        var revokedAt = new DateTime(2030, 1, 15, 0, 0, 0, DateTimeKind.Utc);

        Assert.Throws<ArgumentException>(() => token.Revoke(revokedAt, " "));
    }

    private static RefreshToken CreateToken(
        DateTime? expiresAtUtc = null,
        DateTime? createdAtUtc = null)
    {
        return new RefreshToken(
            "user-123",
            "token-hash",
            expiresAtUtc ?? ExpiresAtUtc,
            createdAtUtc ?? CreatedAtUtc);
    }
}
