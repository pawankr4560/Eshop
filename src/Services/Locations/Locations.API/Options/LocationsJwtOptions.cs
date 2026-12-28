using System.Text;

namespace Locations.API.Options;

public sealed class LocationsJwtOptions
{
    public const string SectionName = "Jwt";

    public const string ValidationMessage =
        "JWT issuer and audience must be configured, and the signing key must contain at least 32 UTF-8 bytes.";

    public string Issuer { get; set; } = string.Empty;

    public string Audience { get; set; } = string.Empty;

    public string SigningKey { get; set; } = string.Empty;

    public static bool IsValid(LocationsJwtOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return !string.IsNullOrWhiteSpace(options.Issuer) &&
               !string.IsNullOrWhiteSpace(options.Audience) &&
               Encoding.UTF8.GetByteCount(options.SigningKey) >= 32;
    }
}
