using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Notification.Infrastructure.Data;
using Notification.Infrastructure.Idempotency;
using Notification.Infrastructure.Options;

namespace Notification.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddNotificationInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<NotificationDatabaseOptions>()
            .Configure(options =>
                options.ConnectionString = configuration.GetConnectionString(NotificationDatabaseOptions.ConnectionStringName) ?? string.Empty)
            .Validate(options => !string.IsNullOrWhiteSpace(options.ConnectionString),
                "The 'NotificationConnection' connection string must be configured.")
            .ValidateOnStart();

        services.AddDbContextFactory<NotificationDbContext>((provider, options) =>
        {
            var databaseOptions = provider.GetRequiredService<IOptions<NotificationDatabaseOptions>>().Value;
            options.UseSqlServer(databaseOptions.ConnectionString);
        });
        services.AddSingleton<IIdempotentEventExecutor, ProcessedIntegrationEventExecutor>();
        return services;
    }
}
