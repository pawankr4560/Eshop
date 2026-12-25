using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Data.Sqlite;
using Microsoft.IdentityModel.Tokens;
using Marketing.Application.Interfaces;
using Marketing.Domain.Entities;
using Marketing.Infrastructure.Data;
using Xunit;

namespace Marketing.IntegrationTests;

public sealed class MarketingApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public MarketingApiFactory()
    {
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:MarketingConnection", "Data Source=marketing-tests;");
        builder.UseSetting("Jwt:Issuer", MarketingApiTestTokens.Issuer);
        builder.UseSetting("Jwt:Audience", MarketingApiTestTokens.Audience);
        builder.UseSetting("Jwt:SigningKey", MarketingApiTestTokens.SigningKey);
        builder.UseSetting("Jwt:AccessTokenLifetime", "00:15:00");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:MarketingConnection"] = "Data Source=marketing-tests;",
                ["Jwt:Issuer"] = MarketingApiTestTokens.Issuer,
                ["Jwt:Audience"] = MarketingApiTestTokens.Audience,
                ["Jwt:SigningKey"] = MarketingApiTestTokens.SigningKey,
                ["Jwt:AccessTokenLifetime"] = "00:15:00"
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextOptionsConfiguration<MarketingDbContext>>();
            services.RemoveAll<DbContextOptions<MarketingDbContext>>();
            services.RemoveAll<MarketingDbContext>();
            services.AddDbContext<MarketingDbContext>(options => options.UseSqlite(_connection));
        });
    }

    public void EnsureDatabaseCreated()
    {
        using var scope = Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<MarketingDbContext>()
            .Database.EnsureCreated();
    }

    public async Task SeedExpiredCouponAsync(Guid campaignId, string code)
    {
        using var scope = Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<ICouponRepository>();
        await repository.AddAsync(
            new Coupon(code, campaignId, DateTime.UtcNow.AddMinutes(-1), 1),
            TestContext.Current.CancellationToken);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _connection.Dispose();
        }

        base.Dispose(disposing);
    }
}

internal static class MarketingApiTestTokens
{
    public const string Issuer = "marketing-api-test-issuer";

    public const string Audience = "marketing-api-test-audience";

    public const string SigningKey = "marketing-api-integration-test-key-with-more-than-32-bytes";

    public static string Create(string? role = null)
    {
        var claims = role is null ? Array.Empty<Claim>() : [new Claim(ClaimTypes.Role, role)];
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)),
            SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            Issuer,
            Audience,
            claims,
            DateTime.UtcNow.AddMinutes(-1),
            DateTime.UtcNow.AddMinutes(5),
            credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
