using Identity.Application.Exceptions;
using Identity.Domain.Entities;
using Identity.Infrastructure.Identity;
using Identity.Infrastructure.Persistence.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Xunit;

namespace Identity.IntegrationTests;

public sealed class RefreshTokenRepositoryTests
{
    private static readonly DateTime CreatedAtUtc = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime FutureExpiryUtc = new(2099, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task AddAsync_ThenGetByTokenHashAsync_ReturnsPersistedToken()
    {
        await using var database = await TestDatabase.CreateAsync();
        var repository = new RefreshTokenRepository(database.Context);
        var refreshToken = CreateToken("hash-add-1");

        await repository.AddAsync(refreshToken, CancellationTokenForTest);
        var found = await repository.GetByTokenHashAsync(refreshToken.TokenHash, CancellationTokenForTest);

        Assert.NotNull(found);
        Assert.Equal(refreshToken.Id, found.Id);
        Assert.Equal(refreshToken.UserId, found.UserId);
        Assert.Equal(refreshToken.TokenHash, found.TokenHash);
        Assert.Equal(refreshToken.ExpiresAtUtc, found.ExpiresAtUtc);
        Assert.Equal(refreshToken.CreatedAtUtc, found.CreatedAtUtc);
    }

    [Fact]
    public async Task GetByTokenHashAsync_WhenHashDoesNotExist_ReturnsNull()
    {
        await using var database = await TestDatabase.CreateAsync();
        var repository = new RefreshTokenRepository(database.Context);

        var found = await repository.GetByTokenHashAsync("missing-hash", CancellationTokenForTest);

        Assert.Null(found);
    }

    [Fact]
    public async Task UpdateAsync_PersistsRevocation()
    {
        await using var database = await TestDatabase.CreateAsync();
        var repository = new RefreshTokenRepository(database.Context);
        var refreshToken = CreateToken("hash-revoke-1");
        await repository.AddAsync(refreshToken, CancellationTokenForTest);
        await using var updateContext = database.CreateContext();
        var updateRepository = new RefreshTokenRepository(updateContext);
        var loaded = await updateRepository.GetByTokenHashAsync(refreshToken.TokenHash, CancellationTokenForTest);
        Assert.NotNull(loaded);
        var revokedAtUtc = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc);

        loaded.Revoke(revokedAtUtc, "hash-replacement-1");
        await updateRepository.UpdateAsync(loaded, CancellationTokenForTest);

        await using var verificationContext = database.CreateContext();
        var persisted = await verificationContext.RefreshTokens
            .SingleAsync(token => token.TokenHash == refreshToken.TokenHash, CancellationTokenForTest);
        Assert.Equal(revokedAtUtc, persisted.RevokedAtUtc);
        Assert.Equal("hash-replacement-1", persisted.ReplacedByTokenHash);
    }

    [Fact]
    public async Task AddAsync_RejectsDuplicateTokenHash()
    {
        await using var database = await TestDatabase.CreateAsync();
        var repository = new RefreshTokenRepository(database.Context);
        await repository.AddAsync(CreateToken("duplicate-hash"), CancellationTokenForTest);

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            repository.AddAsync(CreateToken("duplicate-hash"), CancellationTokenForTest));
    }

    [Fact]
    public async Task RotateAsync_RevokesOldTokenAndPersistsReplacement()
    {
        await using var database = await TestDatabase.CreateAsync();
        var repository = new RefreshTokenRepository(database.Context);
        var oldToken = CreateToken("hash-rotate-old");
        await repository.AddAsync(oldToken, CancellationTokenForTest);
        var oldTokenForRotation = await repository.GetByTokenHashAsync(oldToken.TokenHash, CancellationTokenForTest);
        Assert.NotNull(oldTokenForRotation);
        var replacementToken = CreateToken("hash-rotate-new");
        var revokedAtUtc = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc);
        oldTokenForRotation.Revoke(revokedAtUtc, replacementToken.TokenHash);

        await repository.RotateAsync(oldTokenForRotation, replacementToken, CancellationTokenForTest);

        await using var verificationContext = database.CreateContext();
        var persistedOldToken = await verificationContext.RefreshTokens
            .SingleAsync(token => token.TokenHash == oldToken.TokenHash, CancellationTokenForTest);
        var persistedReplacement = await verificationContext.RefreshTokens
            .SingleAsync(token => token.TokenHash == replacementToken.TokenHash, CancellationTokenForTest);
        Assert.Equal(revokedAtUtc, persistedOldToken.RevokedAtUtc);
        Assert.Equal(replacementToken.TokenHash, persistedOldToken.ReplacedByTokenHash);
        Assert.Equal(replacementToken.Id, persistedReplacement.Id);
    }

    [Fact]
    public async Task RotateAsync_WhenOldTokenIsAlreadyRevoked_RejectsRotation()
    {
        await using var database = await TestDatabase.CreateAsync();
        var repository = new RefreshTokenRepository(database.Context);
        var oldToken = CreateToken("hash-rotate-revoked");
        await repository.AddAsync(oldToken, CancellationTokenForTest);
        var oldTokenForRotation = await repository.GetByTokenHashAsync(oldToken.TokenHash, CancellationTokenForTest);
        Assert.NotNull(oldTokenForRotation);
        oldTokenForRotation.Revoke(
            new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc),
            "hash-prior-replacement");
        await using (var updateContext = database.CreateContext())
        {
            var updateRepository = new RefreshTokenRepository(updateContext);
            await updateRepository.UpdateAsync(oldTokenForRotation, CancellationTokenForTest);
        }

        await Assert.ThrowsAsync<AuthenticationException>(() =>
            repository.RotateAsync(oldTokenForRotation, CreateToken("hash-should-not-insert"), CancellationTokenForTest));
    }

    [Fact]
    public async Task RotateAsync_WhenOldTokenIsExpired_RejectsRotation()
    {
        await using var database = await TestDatabase.CreateAsync();
        var repository = new RefreshTokenRepository(database.Context);
        var expiredToken = new RefreshToken(
            "user-1",
            "hash-rotate-expired",
            new DateTime(2020, 1, 2, 0, 0, 0, DateTimeKind.Utc),
            new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        await repository.AddAsync(expiredToken, CancellationTokenForTest);
        var tokenForRotation = await repository.GetByTokenHashAsync(expiredToken.TokenHash, CancellationTokenForTest);
        Assert.NotNull(tokenForRotation);
        tokenForRotation.Revoke(
            new DateTime(2020, 1, 1, 12, 0, 0, DateTimeKind.Utc),
            "hash-expired-replacement");

        await Assert.ThrowsAsync<AuthenticationException>(() =>
            repository.RotateAsync(tokenForRotation, CreateToken("hash-expired-should-not-insert"), CancellationTokenForTest));
    }

    [Fact]
    public async Task RotateAsync_WhenReplacementInsertFails_RollsBackOldTokenRevocation()
    {
        await using var database = await TestDatabase.CreateAsync();
        var repository = new RefreshTokenRepository(database.Context);
        var oldToken = CreateToken("hash-rollback-old");
        var existingHashOwner = CreateToken("hash-already-taken");
        await repository.AddAsync(oldToken, CancellationTokenForTest);
        await repository.AddAsync(existingHashOwner, CancellationTokenForTest);
        var oldTokenForRotation = await repository.GetByTokenHashAsync(oldToken.TokenHash, CancellationTokenForTest);
        Assert.NotNull(oldTokenForRotation);
        var revokedAtUtc = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc);
        oldTokenForRotation.Revoke(revokedAtUtc, existingHashOwner.TokenHash);

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            repository.RotateAsync(
                oldTokenForRotation,
                CreateToken(existingHashOwner.TokenHash),
                CancellationTokenForTest));

        await using var verificationContext = database.CreateContext();
        var persistedOldToken = await verificationContext.RefreshTokens
            .SingleAsync(token => token.TokenHash == oldToken.TokenHash, CancellationTokenForTest);
        Assert.Null(persistedOldToken.RevokedAtUtc);
        Assert.Null(persistedOldToken.ReplacedByTokenHash);
        Assert.Equal(2, await verificationContext.RefreshTokens.CountAsync(CancellationTokenForTest));
    }

    private static RefreshToken CreateToken(string tokenHash) =>
        new("user-1", tokenHash, FutureExpiryUtc, CreatedAtUtc);

    private static CancellationToken CancellationTokenForTest => TestContext.Current.CancellationToken;

    private sealed class TestDatabase : IAsyncDisposable
    {
        private TestDatabase(SqliteConnection connection, IdentityDbContext context)
        {
            Connection = connection;
            Context = context;
        }

        private SqliteConnection Connection { get; }

        public IdentityDbContext Context { get; }

        public static async Task<TestDatabase> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync(CancellationTokenForTest);
            var options = new DbContextOptionsBuilder<IdentityDbContext>()
                .UseSqlite(connection)
                .Options;
            var context = new SqliteIdentityDbContext(options);
            await context.Database.EnsureCreatedAsync(CancellationTokenForTest);
            return new TestDatabase(connection, context);
        }

        public IdentityDbContext CreateContext()
        {
            var options = new DbContextOptionsBuilder<IdentityDbContext>()
                .UseSqlite(Connection)
                .Options;
            return new SqliteIdentityDbContext(options);
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await Connection.DisposeAsync();
        }
    }

    private sealed class SqliteIdentityDbContext : IdentityDbContext
    {
        public SqliteIdentityDbContext(DbContextOptions<IdentityDbContext> options)
            : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            var utcConverter = new ValueConverter<DateTime, long>(
                value => value.Ticks,
                ticks => new DateTime(ticks, DateTimeKind.Utc));
            var nullableUtcConverter = new ValueConverter<DateTime?, long?>(
                value => value.HasValue ? value.Value.Ticks : null,
                ticks => ticks.HasValue ? new DateTime(ticks.Value, DateTimeKind.Utc) : null);

            builder.Entity<RefreshToken>()
                .Property(token => token.CreatedAtUtc)
                .HasConversion(utcConverter);
            builder.Entity<RefreshToken>()
                .Property(token => token.ExpiresAtUtc)
                .HasConversion(utcConverter);
            builder.Entity<RefreshToken>()
                .Property(token => token.RevokedAtUtc)
                .HasConversion(nullableUtcConverter);
        }
    }
}
