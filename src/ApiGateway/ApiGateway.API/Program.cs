using System.Security.Claims;
using System.Text;
using System.Globalization;
using System.Threading.RateLimiting;
using ApiGateway.API.Middleware;
using ApiGateway.API.Options;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

var rateLimitOptions = builder.Configuration
    .GetSection(GatewayRateLimitOptions.SectionName)
    .Get<GatewayRateLimitOptions>() ?? new GatewayRateLimitOptions();
if (!rateLimitOptions.IsValid())
{
    throw new InvalidOperationException("Rate limiting permit limits and window durations must be positive.");
}

const string corsPolicyName = "AngularDevelopment";
var corsConfiguration = builder.Configuration.GetSection("Cors");
var allowedOrigins = corsConfiguration.GetSection("AllowedOrigins").Get<string[]>() ?? [];
var allowedMethods = corsConfiguration.GetSection("AllowedMethods").Get<string[]>() ?? [];
var allowedHeaders = corsConfiguration.GetSection("AllowedHeaders").Get<string[]>() ?? [];
var exposedHeaders = corsConfiguration.GetSection("ExposedHeaders").Get<string[]>() ?? [];

if (allowedOrigins.Length == 0 || allowedMethods.Length == 0 || allowedHeaders.Length == 0)
{
    throw new InvalidOperationException("The Cors allowed origins, methods, and headers must be configured.");
}

builder.Services.AddCors(options => options.AddPolicy(corsPolicyName, policy =>
{
    policy.WithOrigins(allowedOrigins)
        .WithMethods(allowedMethods)
        .WithHeaders(allowedHeaders);

    if (exposedHeaders.Length > 0)
    {
        policy.WithExposedHeaders(exposedHeaders);
    }
}));

builder.Services.AddOptions<GatewayJwtOptions>()
    .Bind(builder.Configuration.GetSection(GatewayJwtOptions.SectionName))
    .Validate(GatewayJwtOptions.IsValid, GatewayJwtOptions.ValidationMessage)
    .ValidateOnStart();

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();
builder.Services
    .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<GatewayJwtOptions>>((bearerOptions, jwtOptionsAccessor) =>
    {
        var jwtOptions = jwtOptionsAccessor.Value;
        bearerOptions.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateIssuerSigningKey = true,
            ValidateLifetime = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = ClaimTypes.NameIdentifier,
            RoleClaimType = ClaimTypes.Role
        };
    });

builder.Services.AddAuthorization(options =>
    options.AddPolicy(GatewayAuthorizationPolicies.AuthenticatedUser, policy =>
        policy.RequireAuthenticatedUser()));

builder.Services.AddRateLimiter(options =>
{
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetFixedWindowLimiter(
            GetRateLimitPartitionKey(context),
            _ => CreateFixedWindowOptions(rateLimitOptions.Global)));

    options.AddPolicy(GatewayRateLimitOptions.AuthenticationPolicyName, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            GetRateLimitPartitionKey(context),
            _ => CreateFixedWindowOptions(rateLimitOptions.Authentication)));

    options.OnRejected = (rejectionContext, _) =>
    {
        var response = rejectionContext.HttpContext.Response;
        response.StatusCode = StatusCodes.Status429TooManyRequests;
        if (rejectionContext.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan retryAfter))
        {
            var retryAfterSeconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
            response.Headers["Retry-After"] = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
        }

        return ValueTask.CompletedTask;
    };
});

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<RequestLoggingMiddleware>();

app.UseRouting();
app.UseCors(corsPolicyName);
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapGet("/health/live", () => Results.Ok(new { status = "Healthy" }))
    .DisableRateLimiting();
app.MapReverseProxy();

app.Run();

static string GetRateLimitPartitionKey(HttpContext context)
{
    var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
    if (!string.IsNullOrWhiteSpace(userId))
    {
        return $"user:{userId}";
    }

    return $"ip:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";
}

static FixedWindowRateLimiterOptions CreateFixedWindowOptions(FixedWindowRateLimitSettings settings) => new()
{
    PermitLimit = settings.PermitLimit,
    Window = TimeSpan.FromSeconds(settings.WindowSeconds),
    QueueLimit = 0,
    AutoReplenishment = true,
    QueueProcessingOrder = QueueProcessingOrder.OldestFirst
};

public partial class Program;
