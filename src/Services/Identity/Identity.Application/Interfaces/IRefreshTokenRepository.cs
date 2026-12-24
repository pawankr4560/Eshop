using Identity.Domain.Entities;

namespace Identity.Application.Interfaces;

public interface IRefreshTokenRepository
{
    Task AddAsync(RefreshToken refreshToken, CancellationToken cancellationToken = default);

    Task<RefreshToken?> GetByTokenHashAsync(
        string tokenHash,
        CancellationToken cancellationToken = default);

    Task UpdateAsync(RefreshToken refreshToken, CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically persists the revoked existing token and its replacement.
    /// Implementations must not leave either change committed if the other fails.
    /// Concurrent attempts to rotate the same existing token must be protected so only
    /// one rotation succeeds.
    /// AuthenticationService must generate the replacement refresh token and new access
    /// token before calling this method.
    /// </summary>
    Task RotateAsync(
        RefreshToken existingToken,
        RefreshToken replacementToken,
        CancellationToken cancellationToken = default);
}
