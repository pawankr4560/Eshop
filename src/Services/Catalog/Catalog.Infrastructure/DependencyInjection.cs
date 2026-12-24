using Catalog.Application.Repositories;
using Catalog.Infrastructure.Data;
using Catalog.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Catalog.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddCatalogInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<CatalogDbContext>(options =>
            options.UseSqlServer(
                configuration.GetConnectionString("CatalogConnection")));

        services.AddScoped<IProductRepository, ProductRepository>();

        services.AddHealthChecks()
            .AddDbContextCheck<CatalogDbContext>(
                name: "catalog-database",
                tags: new[] { "ready" });

        return services;
    }
}
