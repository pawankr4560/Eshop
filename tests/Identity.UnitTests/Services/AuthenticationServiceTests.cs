using Identity.Application.DTOs;
using Identity.Application.Exceptions;
using Identity.Application.Interfaces;
using Identity.Application.Models;
using Identity.Application.Services;
using Identity.Domain.Entities;
using Moq;
using Xunit;

namespace Identity.UnitTests.Services;

public class AuthenticationServiceTests
{
    private static readonly UserAccount User = new()
    {
        Id = "user-123",
        Email = "user@example.com"
    };

    private static readonly string[] Roles = ["Customer"];

    private static readonly AccessTokenResult AccessToken = new()
    {
        Token = "access-token-value",
        ExpiresAtUtc = new DateTime(2099, 1, 1, 0, 0, 0, DateTimeKind.Utc)
    };

    private static readonly GeneratedRefreshToken GeneratedRefreshToken = new()
    {
        PlainTextToken = "plain-refresh-token-value",
        TokenHash = "refresh-token-hash-value",
        ExpiresAtUtc = new DateTime(2099, 2, 1, 0, 0, 0, DateTimeKind.Utc)
    };

    private readonly Mock<IUserAccountService> _userAccountService = new();
    private readonly Mock<IAccessTokenGenerator> _accessTokenGenerator = new();
    private readonly Mock<IRefreshTokenService> _refreshTokenService = new();
    private readonly Mock<IRefreshTokenRepository> _refreshTokenRepository = new();

    private AuthenticationService CreateService() => new(
        _userAccountService.Object,
        _accessTokenGenerator.Object,
        _refreshTokenService.Object,
        _refreshTokenRepository.Object);

    [Fact]
    public async Task RegisterAsync_CreatesAccountIssuesTokensAndPersistsOnlyRefreshTokenHash()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var request = new RegisterRequest
        {
            Email = User.Email,
            Password = "correct-horse-battery-staple"
        };
        RefreshToken? persistedToken = null;

        _userAccountService
            .Setup(service => service.CreateUserAsync(request.Email, request.Password, cancellationToken))
            .ReturnsAsync(User);
        _userAccountService
            .Setup(service => service.GetRolesAsync(User.Id, cancellationToken))
            .ReturnsAsync(Roles);
        _accessTokenGenerator
            .Setup(generator => generator.GenerateAccessTokenAsync(User, Roles, cancellationToken))
            .ReturnsAsync(AccessToken);
        _refreshTokenService
            .Setup(service => service.GenerateAsync(cancellationToken))
            .ReturnsAsync(GeneratedRefreshToken);
        _refreshTokenRepository
            .Setup(repository => repository.AddAsync(It.IsAny<RefreshToken>(), cancellationToken))
            .Callback<RefreshToken, CancellationToken>((token, _) => persistedToken = token)
            .Returns(Task.CompletedTask);

        var result = await CreateService().RegisterAsync(request, cancellationToken);

        Assert.Equal(AccessToken.Token, result.AccessToken);
        Assert.Equal(AccessToken.ExpiresAtUtc, result.ExpiresAtUtc);
        Assert.Equal(GeneratedRefreshToken.PlainTextToken, result.RefreshToken);
        Assert.NotNull(persistedToken);
        Assert.Equal(User.Id, persistedToken.UserId);
        Assert.Equal(GeneratedRefreshToken.TokenHash, persistedToken.TokenHash);
        Assert.NotEqual(GeneratedRefreshToken.PlainTextToken, persistedToken.TokenHash);
        Assert.Equal(GeneratedRefreshToken.ExpiresAtUtc, persistedToken.ExpiresAtUtc);
        Assert.Equal(DateTimeKind.Utc, persistedToken.CreatedAtUtc.Kind);

        _userAccountService.Verify(
            service => service.CreateUserAsync(request.Email, request.Password, cancellationToken),
            Times.Once);
        _userAccountService.Verify(
            service => service.GetRolesAsync(User.Id, cancellationToken),
            Times.Once);
        _accessTokenGenerator.Verify(
            generator => generator.GenerateAccessTokenAsync(User, Roles, cancellationToken),
            Times.Once);
        _refreshTokenService.Verify(service => service.GenerateAsync(cancellationToken), Times.Once);
        _refreshTokenRepository.Verify(
            repository => repository.AddAsync(It.IsAny<RefreshToken>(), cancellationToken),
            Times.Once);
    }

    [Fact]
    public async Task RegisterAsync_PropagatesAccountConflict()
    {
        var request = new RegisterRequest { Email = User.Email, Password = "password" };
        var conflict = new AccountConflictException("Account exists.");
        _userAccountService
            .Setup(service => service.CreateUserAsync(request.Email, request.Password, It.IsAny<CancellationToken>()))
            .ThrowsAsync(conflict);

        var actual = await Assert.ThrowsAsync<AccountConflictException>(
            () => CreateService().RegisterAsync(request, TestContext.Current.CancellationToken));

        Assert.Same(conflict, actual);
        _userAccountService.Verify(
            service => service.GetRolesAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _refreshTokenRepository.Verify(
            repository => repository.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task LoginAsync_ValidatesCredentialsRetrievesRolesAndPersistsRefreshTokenHash()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var request = new LoginRequest { Email = User.Email, Password = "correct-password" };
        RefreshToken? persistedToken = null;

        _userAccountService
            .Setup(service => service.ValidateCredentialsAsync(request.Email, request.Password, cancellationToken))
            .ReturnsAsync(User);
        _userAccountService
            .Setup(service => service.GetRolesAsync(User.Id, cancellationToken))
            .ReturnsAsync(Roles);
        _accessTokenGenerator
            .Setup(generator => generator.GenerateAccessTokenAsync(User, Roles, cancellationToken))
            .ReturnsAsync(AccessToken);
        _refreshTokenService
            .Setup(service => service.GenerateAsync(cancellationToken))
            .ReturnsAsync(GeneratedRefreshToken);
        _refreshTokenRepository
            .Setup(repository => repository.AddAsync(It.IsAny<RefreshToken>(), cancellationToken))
            .Callback<RefreshToken, CancellationToken>((token, _) => persistedToken = token)
            .Returns(Task.CompletedTask);

        var result = await CreateService().LoginAsync(request, cancellationToken);

        Assert.Equal(AccessToken.Token, result.AccessToken);
        Assert.Equal(AccessToken.ExpiresAtUtc, result.ExpiresAtUtc);
        Assert.Equal(GeneratedRefreshToken.PlainTextToken, result.RefreshToken);
        Assert.NotNull(persistedToken);
        Assert.Equal(GeneratedRefreshToken.TokenHash, persistedToken.TokenHash);
        Assert.NotEqual(GeneratedRefreshToken.PlainTextToken, persistedToken.TokenHash);
        _userAccountService.Verify(
            service => service.ValidateCredentialsAsync(request.Email, request.Password, cancellationToken),
            Times.Once);
        _userAccountService.Verify(
            service => service.GetRolesAsync(User.Id, cancellationToken),
            Times.Once);
        _accessTokenGenerator.Verify(
            generator => generator.GenerateAccessTokenAsync(User, Roles, cancellationToken),
            Times.Once);
        _refreshTokenService.Verify(service => service.GenerateAsync(cancellationToken), Times.Once);
        _refreshTokenRepository.Verify(
            repository => repository.AddAsync(It.IsAny<RefreshToken>(), cancellationToken),
            Times.Once);
    }

    [Fact]
    public async Task LoginAsync_ThrowsAuthenticationExceptionForInvalidCredentials()
    {
        var request = new LoginRequest { Email = User.Email, Password = "wrong-password" };
        _userAccountService
            .Setup(service => service.ValidateCredentialsAsync(
                request.Email,
                request.Password,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserAccount?)null);

        await Assert.ThrowsAsync<AuthenticationException>(
            () => CreateService().LoginAsync(request, TestContext.Current.CancellationToken));

        _userAccountService.Verify(
            service => service.GetRolesAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _accessTokenGenerator.Verify(
            generator => generator.GenerateAccessTokenAsync(
                It.IsAny<UserAccount>(),
                It.IsAny<IReadOnlyCollection<string>>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
        _refreshTokenService.Verify(
            service => service.GenerateAsync(It.IsAny<CancellationToken>()),
            Times.Never);
        _refreshTokenRepository.Verify(
            repository => repository.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task RefreshAsync_HashesLooksUpAndAtomicallyRotatesTokenAfterGeneratingAccessToken()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        const string submittedPlaintext = "submitted-refresh-token";
        const string submittedHash = "submitted-refresh-token-hash";
        var existingToken = CreateRefreshToken(User.Id, submittedHash);
        var request = new RefreshTokenRequest { RefreshToken = submittedPlaintext };
        RefreshToken? replacementEntity = null;

        _refreshTokenService
            .Setup(service => service.HashToken(submittedPlaintext))
            .Returns(submittedHash);
        _refreshTokenRepository
            .Setup(repository => repository.GetByTokenHashAsync(submittedHash, cancellationToken))
            .ReturnsAsync(existingToken);
        _refreshTokenService
            .Setup(service => service.GenerateAsync(cancellationToken))
            .ReturnsAsync(GeneratedRefreshToken);
        _userAccountService
            .Setup(service => service.GetByIdAsync(User.Id, cancellationToken))
            .ReturnsAsync(User);
        _userAccountService
            .Setup(service => service.GetRolesAsync(User.Id, cancellationToken))
            .ReturnsAsync(Roles);

        var sequence = new MockSequence();
        _accessTokenGenerator
            .InSequence(sequence)
            .Setup(generator => generator.GenerateAccessTokenAsync(User, Roles, cancellationToken))
            .ReturnsAsync(AccessToken);
        _refreshTokenRepository
            .InSequence(sequence)
            .Setup(repository => repository.RotateAsync(
                existingToken,
                It.IsAny<RefreshToken>(),
                cancellationToken))
            .Callback<RefreshToken, RefreshToken, CancellationToken>((_, replacement, _) =>
                replacementEntity = replacement)
            .Returns(Task.CompletedTask);

        var result = await CreateService().RefreshAsync(request, cancellationToken);

        Assert.Equal(AccessToken.Token, result.AccessToken);
        Assert.Equal(AccessToken.ExpiresAtUtc, result.ExpiresAtUtc);
        Assert.Equal(GeneratedRefreshToken.PlainTextToken, result.RefreshToken);
        Assert.Equal(submittedHash, existingToken.TokenHash);
        Assert.NotNull(existingToken.RevokedAtUtc);
        Assert.Equal(GeneratedRefreshToken.TokenHash, existingToken.ReplacedByTokenHash);
        Assert.NotNull(replacementEntity);
        Assert.Equal(GeneratedRefreshToken.TokenHash, replacementEntity.TokenHash);
        Assert.NotEqual(GeneratedRefreshToken.PlainTextToken, replacementEntity.TokenHash);
        Assert.Equal(User.Id, replacementEntity.UserId);

        _refreshTokenService.Verify(service => service.HashToken(submittedPlaintext), Times.Once);
        _refreshTokenRepository.Verify(
            repository => repository.GetByTokenHashAsync(submittedHash, cancellationToken),
            Times.Once);
        _refreshTokenService.Verify(service => service.GenerateAsync(cancellationToken), Times.Once);
        _userAccountService.Verify(service => service.GetByIdAsync(User.Id, cancellationToken), Times.Once);
        _userAccountService.Verify(service => service.GetRolesAsync(User.Id, cancellationToken), Times.Once);
        _accessTokenGenerator.Verify(
            generator => generator.GenerateAccessTokenAsync(User, Roles, cancellationToken),
            Times.Once);
        _refreshTokenRepository.Verify(
            repository => repository.RotateAsync(
                existingToken,
                It.IsAny<RefreshToken>(),
                cancellationToken),
            Times.Once);
    }

    [Fact]
    public async Task RefreshAsync_RejectsMissingToken()
    {
        const string plaintext = "unknown-refresh-token";
        const string hash = "unknown-refresh-token-hash";
        _refreshTokenService.Setup(service => service.HashToken(plaintext)).Returns(hash);
        _refreshTokenRepository
            .Setup(repository => repository.GetByTokenHashAsync(hash, It.IsAny<CancellationToken>()))
            .ReturnsAsync((RefreshToken?)null);

        await Assert.ThrowsAsync<AuthenticationException>(() =>
            CreateService().RefreshAsync(
                new RefreshTokenRequest { RefreshToken = plaintext },
                TestContext.Current.CancellationToken));

        _refreshTokenService.Verify(
            service => service.GenerateAsync(It.IsAny<CancellationToken>()),
            Times.Never);
        _refreshTokenRepository.Verify(
            repository => repository.RotateAsync(
                It.IsAny<RefreshToken>(),
                It.IsAny<RefreshToken>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task RefreshAsync_RejectsExpiredToken()
    {
        var expiredToken = CreateRefreshToken(
            User.Id,
            "expired-hash",
            new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        _refreshTokenService.Setup(service => service.HashToken("expired-plaintext")).Returns("expired-hash");
        _refreshTokenRepository
            .Setup(repository => repository.GetByTokenHashAsync("expired-hash", It.IsAny<CancellationToken>()))
            .ReturnsAsync(expiredToken);

        await Assert.ThrowsAsync<AuthenticationException>(() =>
            CreateService().RefreshAsync(
                new RefreshTokenRequest { RefreshToken = "expired-plaintext" },
                TestContext.Current.CancellationToken));

        _userAccountService.Verify(
            service => service.GetByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _refreshTokenRepository.Verify(
            repository => repository.RotateAsync(
                It.IsAny<RefreshToken>(),
                It.IsAny<RefreshToken>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task RefreshAsync_RejectsRevokedToken()
    {
        var revokedToken = CreateRefreshToken(User.Id, "revoked-hash");
        revokedToken.Revoke(
            new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            replacedByTokenHash: null);
        _refreshTokenService.Setup(service => service.HashToken("revoked-plaintext")).Returns("revoked-hash");
        _refreshTokenRepository
            .Setup(repository => repository.GetByTokenHashAsync("revoked-hash", It.IsAny<CancellationToken>()))
            .ReturnsAsync(revokedToken);

        await Assert.ThrowsAsync<AuthenticationException>(() =>
            CreateService().RefreshAsync(
                new RefreshTokenRequest { RefreshToken = "revoked-plaintext" },
                TestContext.Current.CancellationToken));

        _refreshTokenService.Verify(
            service => service.GenerateAsync(It.IsAny<CancellationToken>()),
            Times.Never);
        _refreshTokenRepository.Verify(
            repository => repository.RotateAsync(
                It.IsAny<RefreshToken>(),
                It.IsAny<RefreshToken>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task RefreshAsync_RejectsMissingOwningUser()
    {
        const string plaintext = "valid-refresh-token";
        const string hash = "valid-refresh-token-hash";
        var existingToken = CreateRefreshToken(User.Id, hash);
        _refreshTokenService.Setup(service => service.HashToken(plaintext)).Returns(hash);
        _refreshTokenRepository
            .Setup(repository => repository.GetByTokenHashAsync(hash, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingToken);
        _refreshTokenService
            .Setup(service => service.GenerateAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(GeneratedRefreshToken);
        _userAccountService
            .Setup(service => service.GetByIdAsync(User.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserAccount?)null);

        await Assert.ThrowsAsync<AuthenticationException>(() =>
            CreateService().RefreshAsync(
                new RefreshTokenRequest { RefreshToken = plaintext },
                TestContext.Current.CancellationToken));

        _accessTokenGenerator.Verify(
            generator => generator.GenerateAccessTokenAsync(
                It.IsAny<UserAccount>(),
                It.IsAny<IReadOnlyCollection<string>>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
        _refreshTokenRepository.Verify(
            repository => repository.RotateAsync(
                It.IsAny<RefreshToken>(),
                It.IsAny<RefreshToken>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task RevokeRefreshTokenAsync_RevokesAndPersistsActiveToken()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        const string plaintext = "logout-refresh-token";
        const string hash = "logout-refresh-token-hash";
        var existingToken = CreateRefreshToken(User.Id, hash);
        RefreshToken? updatedToken = null;
        _refreshTokenService.Setup(service => service.HashToken(plaintext)).Returns(hash);
        _refreshTokenRepository
            .Setup(repository => repository.GetByTokenHashAsync(hash, cancellationToken))
            .ReturnsAsync(existingToken);
        _refreshTokenRepository
            .Setup(repository => repository.UpdateAsync(existingToken, cancellationToken))
            .Callback<RefreshToken, CancellationToken>((token, _) => updatedToken = token)
            .Returns(Task.CompletedTask);

        await CreateService().RevokeRefreshTokenAsync(
            new RefreshTokenRequest { RefreshToken = plaintext },
            cancellationToken);

        Assert.NotNull(updatedToken);
        Assert.NotNull(updatedToken.RevokedAtUtc);
        Assert.Null(updatedToken.ReplacedByTokenHash);
        _refreshTokenRepository.Verify(
            repository => repository.GetByTokenHashAsync(hash, cancellationToken),
            Times.Once);
        _refreshTokenRepository.Verify(
            repository => repository.UpdateAsync(existingToken, cancellationToken),
            Times.Once);
    }

    [Fact]
    public async Task RevokeRefreshTokenAsync_RejectsMissingToken()
    {
        _refreshTokenService.Setup(service => service.HashToken("missing-token")).Returns("missing-hash");
        _refreshTokenRepository
            .Setup(repository => repository.GetByTokenHashAsync("missing-hash", It.IsAny<CancellationToken>()))
            .ReturnsAsync((RefreshToken?)null);

        await Assert.ThrowsAsync<AuthenticationException>(() =>
            CreateService().RevokeRefreshTokenAsync(
                new RefreshTokenRequest { RefreshToken = "missing-token" },
                TestContext.Current.CancellationToken));

        _refreshTokenRepository.Verify(
            repository => repository.UpdateAsync(
                It.IsAny<RefreshToken>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RevokeRefreshTokenAsync_RejectsExpiredOrRevokedToken(bool revoked)
    {
        var token = revoked
            ? CreateRefreshToken(User.Id, "inactive-hash")
            : CreateRefreshToken(
                User.Id,
                "inactive-hash",
                new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        if (revoked)
        {
            token.Revoke(
                new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                replacedByTokenHash: null);
        }

        _refreshTokenService.Setup(service => service.HashToken("inactive-token")).Returns("inactive-hash");
        _refreshTokenRepository
            .Setup(repository => repository.GetByTokenHashAsync("inactive-hash", It.IsAny<CancellationToken>()))
            .ReturnsAsync(token);

        await Assert.ThrowsAsync<AuthenticationException>(() =>
            CreateService().RevokeRefreshTokenAsync(
                new RefreshTokenRequest { RefreshToken = "inactive-token" },
                TestContext.Current.CancellationToken));

        _refreshTokenRepository.Verify(
            repository => repository.UpdateAsync(
                It.IsAny<RefreshToken>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private static RefreshToken CreateRefreshToken(
        string userId,
        string tokenHash,
        DateTime? expiresAtUtc = null)
    {
        return new RefreshToken(
            userId,
            tokenHash,
            expiresAtUtc ?? new DateTime(2099, 3, 1, 0, 0, 0, DateTimeKind.Utc),
            new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    }
}
