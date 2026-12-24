using Identity.Application.Interfaces;
using Identity.Infrastructure.Identity;
using Identity.Infrastructure.Options;
using Identity.Infrastructure.Persistence.Repositories;
using Identity.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Identity.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddIdentityInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = configuration.GetConnectionString("IdentityConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "The 'IdentityConnection' connection string must be configured.");
        }

        services.AddDbContext<IdentityDbContext>(options =>
            options.UseSqlServer(connectionString));

        services.AddIdentity<ApplicationUser, IdentityRole>()
            .AddEntityFrameworkStores<IdentityDbContext>()
            .AddDefaultTokenProviders();

        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection("Jwt"))
            .Validate(
                options => TryValidate(options, AccessTokenGenerator.ValidateOptions),
                "JWT options are invalid. Configure a non-empty issuer and audience, a signing key of at least 32 UTF-8 bytes, and an access-token lifetime greater than zero and no more than 24 hours.")
            .ValidateOnStart();

        services.AddOptions<RefreshTokenOptions>()
            .Bind(configuration.GetSection("RefreshToken"))
            .Validate(
                options => TryValidate(options, RefreshTokenService.ValidateOptions),
                "Refresh-token lifetime must be positive and within the supported UTC date range.")
            .ValidateOnStart();

        services.AddScoped<IUserAccountService, UserAccountService>();
        services.AddScoped<IAccessTokenGenerator, AccessTokenGenerator>();
        services.AddScoped<IRefreshTokenService, RefreshTokenService>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IdentitySeeder>();

        return services;
    }

    private static bool TryValidate<TOptions>(
        TOptions options,
        Action<TOptions> validate)
        where TOptions : class
    {
        try
        {
            validate(options);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
