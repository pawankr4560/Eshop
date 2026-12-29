using Inventory.Infrastructure.Data;
using Inventory.Infrastructure.Idempotency;
using Inventory.Infrastructure.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Inventory.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInventoryInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<InventoryDatabaseOptions>()
            .Configure(options =>
                options.ConnectionString = configuration.GetConnectionString(InventoryDatabaseOptions.ConnectionStringName) ?? string.Empty)
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.ConnectionString),
                $"The '{InventoryDatabaseOptions.ConnectionStringName}' connection string must be configured.")
            .ValidateOnStart();

        services.AddDbContextFactory<InventoryDbContext>((serviceProvider, options) =>
        {
            var databaseOptions = serviceProvider.GetRequiredService<IOptions<InventoryDatabaseOptions>>().Value;
            options.UseSqlServer(databaseOptions.ConnectionString);
        });

        services.AddSingleton<IIdempotentEventExecutor, ProcessedIntegrationEventExecutor>();
        return services;
    }
}
