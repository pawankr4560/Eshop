namespace Identity.Application.Models;

public sealed class AccessTokenResult
{
    public string Token { get; set; } = string.Empty;

    public DateTime ExpiresAtUtc { get; set; }
}
