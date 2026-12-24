using System.Reflection;
using Identity.API.Controllers;
using Identity.Application.Exceptions;
using Identity.Domain.Entities;
using Identity.Infrastructure.Identity;
using Identity.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Identity.IntegrationTests;

public sealed class SqlServerRefreshTokenRotationTests
{
    [Fact]
    public async Task RotateAsync_ConcurrentCallsAllowExactlyOneRotation()
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(Path.GetDirectoryName(typeof(AuthController).Assembly.Location)!)
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .AddUserSecrets(typeof(AuthController).Assembly, optional: true)
            .AddEnvironmentVariables()
            .Build();
        var connectionString = configuration.GetConnectionString("IdentityConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Assert.Skip("SQL Server integration test skipped because ConnectionStrings:IdentityConnection is not configured.");
        }

        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        var uniqueSuffix = Guid.NewGuid().ToString("N");
        var oldHash = $"concurrency-old-{uniqueSuffix}";
        var firstReplacementHash = $"concurrency-replacement-a-{uniqueSuffix}";
        var secondReplacementHash = $"concurrency-replacement-b-{uniqueSuffix}";
        var now = DateTime.UtcNow;
        var oldToken = new RefreshToken(
            $"concurrency-user-{uniqueSuffix}",
            oldHash,
            now.AddHours(2),
            now.AddMinutes(-1));

        try
        {
            await using (var setupContext = new IdentityDbContext(options))
            {
                var setupRepository = new RefreshTokenRepository(setupContext);
                await setupRepository.AddAsync(oldToken, TestContext.Current.CancellationToken);
            }

            var firstExistingToken = CreateRevokedCopy(
                oldToken,
                firstReplacementHash,
                DateTime.UtcNow);
            var secondExistingToken = CreateRevokedCopy(
                oldToken,
                secondReplacementHash,
                DateTime.UtcNow);
            var firstReplacement = new RefreshToken(
                oldToken.UserId,
                firstReplacementHash,
                now.AddHours(3),
                now);
            var secondReplacement = new RefreshToken(
                oldToken.UserId,
                secondReplacementHash,
                now.AddHours(3),
                now);
            var startGate = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);

            var firstRotation = RotateWhenReleasedAsync(
                startGate,
                options,
                firstExistingToken,
                firstReplacement);
            var secondRotation = RotateWhenReleasedAsync(
                startGate,
                options,
                secondExistingToken,
                secondReplacement);
            startGate.SetResult();
            var results = await Task.WhenAll(firstRotation, secondRotation);

            Assert.Single(results, result => result is null);
            Assert.Single(results, result => result is AuthenticationException);

            await using var verificationContext = new IdentityDbContext(options);
            var oldRow = await verificationContext.RefreshTokens
                .AsNoTracking()
                .Where(token => token.Id == oldToken.Id)
                .Select(token => new
                {
                    token.RevokedAtUtc,
                    token.ReplacedByTokenHash
                })
                .SingleAsync(TestContext.Current.CancellationToken);
            var replacementCount = await verificationContext.RefreshTokens
                .CountAsync(
                    token => token.TokenHash == firstReplacementHash ||
                             token.TokenHash == secondReplacementHash,
                    TestContext.Current.CancellationToken);

            Assert.NotNull(oldRow.RevokedAtUtc);
            Assert.Contains(oldRow.ReplacedByTokenHash, new[] { firstReplacementHash, secondReplacementHash });
            Assert.Equal(1, replacementCount);
        }
        finally
        {
            await using var cleanupContext = new IdentityDbContext(options);
            await cleanupContext.RefreshTokens
                .Where(token => token.TokenHash == oldHash ||
                                token.TokenHash == firstReplacementHash ||
                                token.TokenHash == secondReplacementHash)
                .ExecuteDeleteAsync(CancellationToken.None);
        }
    }

    private static async Task<Exception?> RotateWhenReleasedAsync(
        TaskCompletionSource startGate,
        DbContextOptions<IdentityDbContext> options,
        RefreshToken existingToken,
        RefreshToken replacementToken)
    {
        await startGate.Task.WaitAsync(TestContext.Current.CancellationToken);

        try
        {
            await using var context = new IdentityDbContext(options);
            var repository = new RefreshTokenRepository(context);
            await repository.RotateAsync(
                existingToken,
                replacementToken,
                TestContext.Current.CancellationToken);
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    private static RefreshToken CreateRevokedCopy(
        RefreshToken source,
        string replacementHash,
        DateTime revokedAtUtc)
    {
        var copy = new RefreshToken(
            source.UserId,
            source.TokenHash,
            source.ExpiresAtUtc,
            source.CreatedAtUtc);
        var idField = typeof(RefreshToken).GetField(
            "<Id>k__BackingField",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(idField);
        idField.SetValue(copy, source.Id);
        copy.Revoke(revokedAtUtc, replacementHash);
        return copy;
    }
}
