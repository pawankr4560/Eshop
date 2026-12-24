namespace Identity.Infrastructure.Options;

public sealed class RefreshTokenOptions
{
    public TimeSpan Lifetime { get; set; }
}
