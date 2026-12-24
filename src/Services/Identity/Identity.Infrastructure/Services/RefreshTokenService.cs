using System.Security.Cryptography;
using System.Text;
using Identity.Application.Interfaces;
using Identity.Application.Models;
using Identity.Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace Identity.Infrastructure.Services;

public sealed class RefreshTokenService : IRefreshTokenService
{
    private const int RandomTokenByteCount = 64;

    private readonly TimeSpan _lifetime;

    public RefreshTokenService(IOptions<RefreshTokenOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        ValidateOptions(options.Value);
        _lifetime = options.Value.Lifetime;
    }

    internal static void ValidateOptions(RefreshTokenOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.Lifetime <= TimeSpan.Zero)
        {
            throw new InvalidOperationException(
                "The refresh-token lifetime must be greater than zero.");
        }

        if (options.Lifetime > DateTime.MaxValue - DateTime.UtcNow)
        {
            throw new InvalidOperationException(
                "The configured refresh-token lifetime exceeds the supported UTC date range.");
        }
    }

    public Task<GeneratedRefreshToken> GenerateAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var plaintextToken = EncodeBase64Url(RandomNumberGenerator.GetBytes(RandomTokenByteCount));
        var tokenHash = HashToken(plaintextToken);
        var createdAtUtc = DateTime.UtcNow;

        DateTime expiresAtUtc;
        try
        {
            expiresAtUtc = createdAtUtc.Add(_lifetime);
        }
        catch (ArgumentOutOfRangeException exception)
        {
            throw new InvalidOperationException(
                "The configured refresh-token lifetime exceeds the supported UTC date range.",
                exception);
        }

        return Task.FromResult(new GeneratedRefreshToken
        {
            PlainTextToken = plaintextToken,
            TokenHash = tokenHash,
            ExpiresAtUtc = expiresAtUtc
        });
    }

    public string HashToken(string plainTextToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(plainTextToken);

        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(plainTextToken));
        return Convert.ToHexString(hashBytes);
    }

    private static string EncodeBase64Url(byte[] bytes)
    {
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }
}
