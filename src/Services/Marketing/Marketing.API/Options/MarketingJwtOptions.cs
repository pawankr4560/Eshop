using System.Text;

namespace Marketing.API.Options;

public sealed class MarketingJwtOptions
{
    public const string SectionName = "Jwt";

    public const string ValidationMessage =
        "JWT issuer and audience must be configured, the signing key must contain at least 32 UTF-8 bytes, and access-token lifetime must be positive and no more than 24 hours.";

    public string Issuer { get; set; } = string.Empty;

    public string Audience { get; set; } = string.Empty;

    public string SigningKey { get; set; } = string.Empty;

    public TimeSpan AccessTokenLifetime { get; set; }

    public static bool IsValid(MarketingJwtOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return !string.IsNullOrWhiteSpace(options.Issuer) &&
               !string.IsNullOrWhiteSpace(options.Audience) &&
               Encoding.UTF8.GetByteCount(options.SigningKey) >= 32 &&
               options.AccessTokenLifetime > TimeSpan.Zero &&
               options.AccessTokenLifetime <= TimeSpan.FromDays(1);
    }
}
