using Identity.Application.Models;

namespace Identity.Application.Interfaces;

public interface IRefreshTokenService
{
    Task<GeneratedRefreshToken> GenerateAsync(CancellationToken cancellationToken = default);

    string HashToken(string plainTextToken);
}
