using Microsoft.Extensions.DependencyInjection;
using Locations.Application.Services;

namespace Locations.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddLocationsApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<ILocationsService, LocationsService>();
        return services;
    }
}
