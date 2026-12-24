using Identity.Application.DTOs;
using Identity.Application.Exceptions;
using Identity.Application.Interfaces;
using Identity.Application.Models;
using Identity.Domain.Entities;

namespace Identity.Application.Services;

public sealed class AuthenticationService : IAuthenticationService
{
    private const string InvalidCredentialsMessage = "The supplied credentials are invalid.";
    private const string InvalidRefreshTokenMessage = "The refresh token is invalid or inactive.";

    private readonly IUserAccountService _userAccountService;
    private readonly IAccessTokenGenerator _accessTokenGenerator;
    private readonly IRefreshTokenService _refreshTokenService;
    private readonly IRefreshTokenRepository _refreshTokenRepository;

    public AuthenticationService(
        IUserAccountService userAccountService,
        IAccessTokenGenerator accessTokenGenerator,
        IRefreshTokenService refreshTokenService,
        IRefreshTokenRepository refreshTokenRepository)
    {
        _userAccountService = userAccountService;
        _accessTokenGenerator = accessTokenGenerator;
        _refreshTokenService = refreshTokenService;
        _refreshTokenRepository = refreshTokenRepository;
    }

    public async Task<AuthResponse> RegisterAsync(
        RegisterRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var user = await _userAccountService.CreateUserAsync(
            request.Email,
            request.Password,
            cancellationToken);

        var roles = await _userAccountService.GetRolesAsync(user.Id, cancellationToken);
        var accessToken = await _accessTokenGenerator.GenerateAccessTokenAsync(
            user,
            roles,
            cancellationToken);
        var refreshToken = await _refreshTokenService.GenerateAsync(cancellationToken);

        var now = DateTime.UtcNow;
        var refreshTokenEntity = CreateRefreshTokenEntity(user.Id, refreshToken, now);
        await _refreshTokenRepository.AddAsync(refreshTokenEntity, cancellationToken);

        return CreateAuthResponse(accessToken, refreshToken);
    }

    public async Task<AuthResponse> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var user = await _userAccountService.ValidateCredentialsAsync(
            request.Email,
            request.Password,
            cancellationToken);

        if (user is null)
        {
            throw new AuthenticationException(InvalidCredentialsMessage);
        }

        var roles = await _userAccountService.GetRolesAsync(user.Id, cancellationToken);
        var accessToken = await _accessTokenGenerator.GenerateAccessTokenAsync(
            user,
            roles,
            cancellationToken);
        var refreshToken = await _refreshTokenService.GenerateAsync(cancellationToken);

        var now = DateTime.UtcNow;
        var refreshTokenEntity = CreateRefreshTokenEntity(user.Id, refreshToken, now);
        await _refreshTokenRepository.AddAsync(refreshTokenEntity, cancellationToken);

        return CreateAuthResponse(accessToken, refreshToken);
    }

    public async Task<AuthResponse> RefreshAsync(
        RefreshTokenRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var tokenHash = _refreshTokenService.HashToken(request.RefreshToken);
        var existingToken = await _refreshTokenRepository.GetByTokenHashAsync(
            tokenHash,
            cancellationToken);
        var now = DateTime.UtcNow;

        if (existingToken is null || !existingToken.IsActive(now))
        {
            throw new AuthenticationException(InvalidRefreshTokenMessage);
        }

        var replacementToken = await _refreshTokenService.GenerateAsync(cancellationToken);
        var user = await _userAccountService.GetByIdAsync(existingToken.UserId, cancellationToken);

        if (user is null)
        {
            throw new AuthenticationException(InvalidRefreshTokenMessage);
        }

        var roles = await _userAccountService.GetRolesAsync(user.Id, cancellationToken);
        var accessToken = await _accessTokenGenerator.GenerateAccessTokenAsync(
            user,
            roles,
            cancellationToken);

        var replacementTokenEntity = CreateRefreshTokenEntity(user.Id, replacementToken, now);
        existingToken.Revoke(now, replacementToken.TokenHash);

        await _refreshTokenRepository.RotateAsync(
            existingToken,
            replacementTokenEntity,
            cancellationToken);

        return CreateAuthResponse(accessToken, replacementToken);
    }

    public async Task RevokeRefreshTokenAsync(
        RefreshTokenRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var tokenHash = _refreshTokenService.HashToken(request.RefreshToken);
        var refreshToken = await _refreshTokenRepository.GetByTokenHashAsync(
            tokenHash,
            cancellationToken);
        var now = DateTime.UtcNow;

        if (refreshToken is null || !refreshToken.IsActive(now))
        {
            throw new AuthenticationException(InvalidRefreshTokenMessage);
        }

        refreshToken.Revoke(now, replacedByTokenHash: null);
        await _refreshTokenRepository.UpdateAsync(refreshToken, cancellationToken);
    }

    private static RefreshToken CreateRefreshTokenEntity(
        string userId,
        GeneratedRefreshToken generatedToken,
        DateTime createdAtUtc)
    {
        return new RefreshToken(
            userId,
            generatedToken.TokenHash,
            generatedToken.ExpiresAtUtc,
            createdAtUtc);
    }

    private static AuthResponse CreateAuthResponse(
        AccessTokenResult accessToken,
        GeneratedRefreshToken refreshToken)
    {
        return new AuthResponse
        {
            AccessToken = accessToken.Token,
            ExpiresAtUtc = accessToken.ExpiresAtUtc,
            RefreshToken = refreshToken.PlainTextToken
        };
    }
}
