using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Marketing.Application.Interfaces;
using Marketing.Infrastructure.Data;
using Marketing.Infrastructure.Repositories;

namespace Marketing.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddMarketingInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = configuration.GetConnectionString("MarketingConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "The 'MarketingConnection' connection string must be configured.");
        }

        services.AddDbContext<MarketingDbContext>(options => options.UseSqlServer(connectionString));
        services.AddScoped<ICampaignRepository, CampaignRepository>();
        services.AddScoped<ICouponRepository, CouponRepository>();
        return services;
    }
}
