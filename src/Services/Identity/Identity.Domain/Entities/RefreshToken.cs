namespace Identity.Domain.Entities;

public sealed class RefreshToken
{
    public Guid Id { get; }

    public string UserId { get; }

    public string TokenHash { get; }

    public DateTime ExpiresAtUtc { get; }

    public DateTime CreatedAtUtc { get; }

    public DateTime? RevokedAtUtc { get; private set; }

    public string? ReplacedByTokenHash { get; private set; }

    public RefreshToken(
        string userId,
        string tokenHash,
        DateTime expiresAtUtc,
        DateTime createdAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);
        EnsureUtc(expiresAtUtc, nameof(expiresAtUtc));
        EnsureUtc(createdAtUtc, nameof(createdAtUtc));

        if (expiresAtUtc <= createdAtUtc)
        {
            throw new ArgumentException("The expiration time must be after the creation time.", nameof(expiresAtUtc));
        }

        Id = Guid.NewGuid();
        UserId = userId;
        TokenHash = tokenHash;
        ExpiresAtUtc = expiresAtUtc;
        CreatedAtUtc = createdAtUtc;
    }

    public bool IsActive(DateTime utcNow)
    {
        EnsureUtc(utcNow, nameof(utcNow));
        return RevokedAtUtc is null && ExpiresAtUtc > utcNow;
    }

    public void Revoke(DateTime utcNow, string? replacedByTokenHash)
    {
        EnsureUtc(utcNow, nameof(utcNow));

        if (replacedByTokenHash is not null && string.IsNullOrWhiteSpace(replacedByTokenHash))
        {
            throw new ArgumentException("A replacement token hash cannot be empty.", nameof(replacedByTokenHash));
        }

        if (RevokedAtUtc is not null)
        {
            throw new InvalidOperationException("The refresh token has already been revoked.");
        }

        RevokedAtUtc = utcNow;
        ReplacedByTokenHash = replacedByTokenHash;
    }

    private static void EnsureUtc(DateTime value, string parameterName)
    {
        if (value.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("The date and time must be UTC.", parameterName);
        }
    }
}
