using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Payment.Infrastructure.Data;
using Payment.Infrastructure.Authorization;
using Payment.Infrastructure.Options;

namespace Payment.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddPaymentInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<PaymentDatabaseOptions>()
            .Configure(options =>
                options.ConnectionString = configuration.GetConnectionString(PaymentDatabaseOptions.ConnectionStringName) ?? string.Empty)
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.ConnectionString),
                $"The '{PaymentDatabaseOptions.ConnectionStringName}' connection string must be configured.")
            .ValidateOnStart();

        services.AddDbContextFactory<PaymentDbContext>((serviceProvider, options) =>
        {
            var databaseOptions = serviceProvider.GetRequiredService<IOptions<PaymentDatabaseOptions>>().Value;
            options.UseSqlServer(databaseOptions.ConnectionString);
        });

        services.AddOptions<PaymentSimulationOptions>()
            .Bind(configuration.GetSection(PaymentSimulationOptions.SectionName))
            .Validate(PaymentSimulationOptions.IsValid, PaymentSimulationOptions.ValidationMessage)
            .ValidateOnStart();

        services.AddOptions<PaymentRoutingOptions>()
            .Bind(configuration.GetSection(PaymentRoutingOptions.SectionName))
            .Validate(PaymentRoutingOptions.IsValid, PaymentRoutingOptions.ValidationMessage)
            .ValidateOnStart();

        services.AddSingleton<IPaymentAuthorizationProcessor, PaymentAuthorizationProcessor>();

        return services;
    }
}
