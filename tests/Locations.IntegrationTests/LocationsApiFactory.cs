using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Locations.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;

namespace Locations.IntegrationTests;

public sealed class LocationsApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public LocationsApiFactory()
    {
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:LocationsConnection", "Data Source=locations-tests;");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:LocationsConnection"] = "Data Source=locations-tests;",
                ["Jwt:Issuer"] = LocationsApiTestTokens.Issuer,
                ["Jwt:Audience"] = LocationsApiTestTokens.Audience,
                ["Jwt:SigningKey"] = LocationsApiTestTokens.SigningKey,
                ["OpenTelemetry:OtlpEndpoint"] = string.Empty
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextOptionsConfiguration<LocationsDbContext>>();
            services.RemoveAll<DbContextOptions<LocationsDbContext>>();
            services.RemoveAll<LocationsDbContext>();
            services.AddDbContext<LocationsDbContext>(options => options.UseSqlite(_connection));
        });
    }

    public void EnsureDatabaseCreated()
    {
        using var scope = Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<LocationsDbContext>()
            .Database.EnsureCreated();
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

internal static class LocationsApiTestTokens
{
    public const string Issuer = "locations-api-test-issuer";

    public const string Audience = "locations-api-test-audience";

    public const string SigningKey = "locations-api-integration-test-key-with-more-than-32-bytes";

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
