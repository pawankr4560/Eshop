namespace ApiGateway.API.Options;

public sealed class GatewayRateLimitOptions
{
    public const string SectionName = "RateLimiting";

    public const string AuthenticationPolicyName = "AuthenticationEndpoints";

    public FixedWindowRateLimitSettings Global { get; set; } = new()
    {
        PermitLimit = 120,
        WindowSeconds = 60
    };

    public FixedWindowRateLimitSettings Authentication { get; set; } = new()
    {
        PermitLimit = 10,
        WindowSeconds = 60
    };

    public bool IsValid() => Global.IsValid() && Authentication.IsValid();
}

public sealed class FixedWindowRateLimitSettings
{
    public int PermitLimit { get; set; }

    public int WindowSeconds { get; set; }

    public bool IsValid() => PermitLimit > 0 && WindowSeconds > 0;
}
