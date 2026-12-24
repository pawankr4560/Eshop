using Identity.API.Controllers;
using Identity.Infrastructure.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Identity.IntegrationTests;

public sealed class IdentityApiFactory : WebApplicationFactory<AuthController>
{
    private const string TestSigningKey = "identity-api-integration-test-signing-key-over-32-bytes";

    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public IdentityApiFactory()
    {
        _connection.Open();

        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseSqlite(_connection)
            .Options;
        using var context = new SqliteIdentityDbContext(options);
        context.Database.EnsureCreated();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:IdentityConnection"] = "Server=localhost;Database=identity-test;User Id=test;Password=test;TrustServerCertificate=True",
                ["Jwt:Issuer"] = "identity-integration-test-issuer",
                ["Jwt:Audience"] = "identity-integration-test-audience",
                ["Jwt:SigningKey"] = TestSigningKey,
                ["Jwt:AccessTokenLifetime"] = "00:15:00",
                ["RefreshToken:Lifetime"] = "7.00:00:00"
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextOptionsConfiguration<IdentityDbContext>>();
            services.RemoveAll<DbContextOptions<IdentityDbContext>>();
            services.RemoveAll<IdentityDbContext>();
            services.AddDbContext<IdentityDbContext>(options => options.UseSqlite(_connection));
            services.RemoveAll<IdentityDbContext>();
            services.AddScoped<IdentityDbContext>(serviceProvider =>
                new SqliteIdentityDbContext(
                    serviceProvider.GetRequiredService<DbContextOptions<IdentityDbContext>>()));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _connection.Dispose();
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

            builder.Entity<Identity.Domain.Entities.RefreshToken>()
                .Property(token => token.CreatedAtUtc)
                .HasConversion(utcConverter);
            builder.Entity<Identity.Domain.Entities.RefreshToken>()
                .Property(token => token.ExpiresAtUtc)
                .HasConversion(utcConverter);
            builder.Entity<Identity.Domain.Entities.RefreshToken>()
                .Property(token => token.RevokedAtUtc)
                .HasConversion(nullableUtcConverter);
        }
    }
}
