namespace Identity.Application.DTOs;

public sealed class AuthResponse
{
    public string AccessToken { get; set; } = string.Empty;

    /// <summary>The expiration time of the access token, not the refresh token.</summary>
    public DateTime ExpiresAtUtc { get; set; }

    public string RefreshToken { get; set; } = string.Empty;

    public string TokenType { get; set; } = "Bearer";
}
