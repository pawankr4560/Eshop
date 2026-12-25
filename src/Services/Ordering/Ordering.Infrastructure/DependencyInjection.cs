using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Ordering.Application.Interfaces;
using Ordering.Infrastructure.Data;
using Ordering.Infrastructure.Options;
using Ordering.Infrastructure.Repositories;
using Ordering.Infrastructure.Services;

namespace Ordering.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddOrderingInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<OrderingDatabaseOptions>()
            .Configure(options =>
                options.ConnectionString = configuration.GetConnectionString(OrderingDatabaseOptions.ConnectionStringName) ?? string.Empty)
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.ConnectionString),
                $"The '{OrderingDatabaseOptions.ConnectionStringName}' connection string must be configured.")
            .ValidateOnStart();

        services.AddOptions<CatalogApiOptions>()
            .Bind(configuration.GetSection(CatalogApiOptions.SectionName))
            .Validate(
                options => Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var uri) &&
                           (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps),
                "CatalogApi:BaseUrl must be an absolute HTTP or HTTPS URL.")
            .ValidateOnStart();

        services.AddDbContext<OrderingDbContext>((serviceProvider, options) =>
        {
            var databaseOptions = serviceProvider.GetRequiredService<IOptions<OrderingDatabaseOptions>>().Value;
            options.UseSqlServer(databaseOptions.ConnectionString);
        });

        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddHttpClient<IProductService, CatalogProductService>((serviceProvider, httpClient) =>
        {
            var catalogOptions = serviceProvider.GetRequiredService<IOptions<CatalogApiOptions>>().Value;
            httpClient.BaseAddress = new Uri(catalogOptions.BaseUrl, UriKind.Absolute);
        });

        return services;
    }
}
