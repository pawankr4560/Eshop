using Microsoft.Extensions.DependencyInjection;
using Marketing.Application.Services;

namespace Marketing.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddMarketingApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IMarketingService, MarketingService>();
        return services;
    }
}
