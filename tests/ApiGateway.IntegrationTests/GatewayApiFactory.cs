using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace ApiGateway.IntegrationTests;

public sealed class GatewayApiFactory(
    string downstreamAddress,
    int globalPermitLimit = 100,
    int authenticationPermitLimit = 20) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("RateLimiting:Global:PermitLimit", globalPermitLimit.ToString());
        builder.UseSetting("RateLimiting:Global:WindowSeconds", "60");
        builder.UseSetting("RateLimiting:Authentication:PermitLimit", authenticationPermitLimit.ToString());
        builder.UseSetting("RateLimiting:Authentication:WindowSeconds", "60");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            var settings = new Dictionary<string, string?>
            {
                ["Jwt:Issuer"] = GatewayTestTokens.Issuer,
                ["Jwt:Audience"] = GatewayTestTokens.Audience,
                ["Jwt:SigningKey"] = GatewayTestTokens.SigningKey,
                ["RateLimiting:Global:PermitLimit"] = globalPermitLimit.ToString(),
                ["RateLimiting:Global:WindowSeconds"] = "60",
                ["RateLimiting:Authentication:PermitLimit"] = authenticationPermitLimit.ToString(),
                ["RateLimiting:Authentication:WindowSeconds"] = "60",
                ["OpenTelemetry:OtlpEndpoint"] = string.Empty
            };

            foreach (var clusterId in new[]
                     {
                         "catalog-cluster", "identity-cluster", "basket-cluster",
                         "ordering-cluster", "marketing-cluster", "locations-cluster"
                     })
            {
                var destinationId = clusterId.Replace("-cluster", "-destination", StringComparison.Ordinal);
                settings[$"ReverseProxy:Clusters:{clusterId}:Destinations:{destinationId}:Address"] = downstreamAddress;
            }

            configuration.AddInMemoryCollection(settings);
        });
    }
}

internal static class GatewayTestTokens
{
    public const string Issuer = "gateway-integration-test-issuer";

    public const string Audience = "gateway-integration-test-audience";

    public const string SigningKey = "gateway-only-test-signing-key-with-more-than-32-bytes";

    public static string Create(string userId)
    {
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)),
            SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            Issuer,
            Audience,
            [new Claim(ClaimTypes.NameIdentifier, userId)],
            DateTime.UtcNow.AddMinutes(-1),
            DateTime.UtcNow.AddMinutes(5),
            credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
