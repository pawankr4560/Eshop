using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace Basket.IntegrationTests;

internal static class BasketApiTestTokens
{
    public const string Issuer = "basket-api-test-issuer";

    public const string Audience = "basket-api-test-audience";

    public const string SigningKey = "basket-api-integration-test-key-with-more-than-32-bytes";

    public static string Create(string? customerId)
    {
        var claims = customerId is null
            ? Array.Empty<Claim>()
            : [new Claim(ClaimTypes.NameIdentifier, customerId)];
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
