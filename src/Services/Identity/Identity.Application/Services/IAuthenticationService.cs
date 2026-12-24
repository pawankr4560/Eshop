using Identity.Application.DTOs;

namespace Identity.Application.Services;

public interface IAuthenticationService
{
    /// <summary>
    /// Creates an account and issues access and refresh tokens.
    /// </summary>
    /// <remarks>
    /// Account creation and refresh-token persistence are separate operations and are not
    /// covered by one transaction. Unexpected token-generation or persistence failures
    /// propagate and must not be treated as successful registration.
    /// </remarks>
    Task<AuthResponse> RegisterAsync(
        RegisterRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates credentials and issues access and refresh tokens.
    /// </summary>
    /// <exception cref="Identity.Application.Exceptions.AuthenticationException">
    /// Thrown when the credentials are invalid.
    /// </exception>
    Task<AuthResponse> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Rotates a refresh token and issues new access and refresh tokens.
    /// </summary>
    /// <remarks>
    /// Generate the replacement refresh token and new access token before calling
    /// <see cref="Identity.Application.Interfaces.IRefreshTokenRepository.RotateAsync"/>
    /// so token-generation failures
    /// cannot occur after the rotation is committed.
    /// </remarks>
    /// <exception cref="Identity.Application.Exceptions.AuthenticationException">
    /// Thrown when the refresh token is unknown, expired, or revoked.
    /// </exception>
    Task<AuthResponse> RefreshAsync(
        RefreshTokenRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Revokes an active refresh token.</summary>
    /// <exception cref="Identity.Application.Exceptions.AuthenticationException">
    /// Thrown when the refresh token is unknown, expired, or revoked.
    /// </exception>
    Task RevokeRefreshTokenAsync(
        RefreshTokenRequest request,
        CancellationToken cancellationToken = default);
}
