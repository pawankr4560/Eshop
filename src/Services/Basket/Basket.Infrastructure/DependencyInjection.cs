using Basket.Application.Interfaces;
using Basket.Infrastructure.Options;
using Basket.Infrastructure.Persistence;
using Basket.Infrastructure.Services;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Basket.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddBasketInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<RedisOptions>()
            .Bind(configuration.GetSection(RedisOptions.SectionName))
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.Configuration),
                "Redis:Configuration must contain the Redis connection configuration.")
            .Validate(
                options => options.BasketExpiration > TimeSpan.Zero &&
                           options.BasketExpiration <= TimeSpan.FromDays(365),
                "Redis:BasketExpiration must be greater than zero and no more than 365 days.")
            .ValidateOnStart();

        services.AddOptions<CatalogApiOptions>()
            .Bind(configuration.GetSection(CatalogApiOptions.SectionName))
            .Validate(
                options => Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var uri) &&
                           (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps),
                "CatalogApi:BaseUrl must be an absolute HTTP or HTTPS URL.")
            .ValidateOnStart();

        services.AddStackExchangeRedisCache(options =>
        {
            options.Configuration = configuration[$"{RedisOptions.SectionName}:Configuration"];
        });
        services.AddScoped<IBasketRepository, RedisBasketRepository>();
        services.AddHttpClient<IProductService, CatalogProductService>((serviceProvider, httpClient) =>
        {
            var catalogOptions = serviceProvider
                .GetRequiredService<IOptions<CatalogApiOptions>>()
                .Value;
            httpClient.BaseAddress = new Uri(catalogOptions.BaseUrl, UriKind.Absolute);
        });

        return services;
    }
}
