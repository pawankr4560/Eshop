using Identity.Application.Exceptions;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Identity.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence.Repositories;

public sealed class RefreshTokenRepository : IRefreshTokenRepository
{
    private const string InactiveTokenMessage = "The refresh token is invalid or inactive.";

    private readonly IdentityDbContext _context;

    public RefreshTokenRepository(IdentityDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(
        RefreshToken refreshToken,
        CancellationToken cancellationToken = default)
    {
        await _context.RefreshTokens.AddAsync(refreshToken, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public Task<RefreshToken?> GetByTokenHashAsync(
        string tokenHash,
        CancellationToken cancellationToken = default)
    {
        return _context.RefreshTokens
            .AsNoTracking()
            .SingleOrDefaultAsync(
                refreshToken => refreshToken.TokenHash == tokenHash,
                cancellationToken);
    }

    public async Task UpdateAsync(
        RefreshToken refreshToken,
        CancellationToken cancellationToken = default)
    {
        _context.RefreshTokens.Update(refreshToken);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task RotateAsync(
        RefreshToken existingToken,
        RefreshToken replacementToken,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(existingToken);
        ArgumentNullException.ThrowIfNull(replacementToken);

        if (existingToken.RevokedAtUtc is not DateTime revokedAtUtc ||
            string.IsNullOrWhiteSpace(existingToken.ReplacedByTokenHash))
        {
            throw new AuthenticationException(InactiveTokenMessage);
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var currentUtcTime = DateTime.UtcNow;
            var updatedRows = await _context.RefreshTokens
                .Where(refreshToken =>
                    refreshToken.Id == existingToken.Id &&
                    refreshToken.RevokedAtUtc == null &&
                    refreshToken.ExpiresAtUtc > currentUtcTime)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(refreshToken => refreshToken.RevokedAtUtc, revokedAtUtc)
                        .SetProperty(
                            refreshToken => refreshToken.ReplacedByTokenHash,
                            existingToken.ReplacedByTokenHash),
                    cancellationToken);

            if (updatedRows != 1)
            {
                throw new AuthenticationException(InactiveTokenMessage);
            }

            await _context.RefreshTokens.AddAsync(replacementToken, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception operationException)
        {
            try
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            catch (Exception rollbackException)
            {
                operationException.Data["RollbackException"] = rollbackException;
            }

            throw;
        }
    }
}
