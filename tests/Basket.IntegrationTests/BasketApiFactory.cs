using Basket.Application.Interfaces;
using Basket.Application.Models;
using Basket.Domain.Entities;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using BasketEntity = Basket.Domain.Entities.Basket;

namespace Basket.IntegrationTests;

public sealed class BasketApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Redis:Configuration"] = "localhost:6379",
                ["Redis:BasketExpiration"] = "7.00:00:00",
                ["CatalogApi:BaseUrl"] = "https://catalog.test/",
                ["Jwt:Issuer"] = BasketApiTestTokens.Issuer,
                ["Jwt:Audience"] = BasketApiTestTokens.Audience,
                ["Jwt:SigningKey"] = BasketApiTestTokens.SigningKey,
                ["Jwt:AccessTokenLifetime"] = "00:15:00"
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IBasketRepository>();
            services.AddSingleton<IBasketRepository, InMemoryBasketRepository>();
            services.RemoveAll<IProductService>();
            services.AddSingleton<IProductService, StubProductService>();
        });
    }

    private sealed class InMemoryBasketRepository : IBasketRepository
    {
        private readonly Dictionary<string, BasketEntity> _baskets = new(StringComparer.Ordinal);

        public Task<BasketEntity?> GetByCustomerIdAsync(
            string customerId,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _baskets.TryGetValue(customerId, out var basket);
            return Task.FromResult(basket);
        }

        public Task SaveAsync(BasketEntity basket, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _baskets[basket.CustomerId] = basket;
            return Task.CompletedTask;
        }

        public Task DeleteAsync(string customerId, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _baskets.Remove(customerId);
            return Task.CompletedTask;
        }
    }

    private sealed class StubProductService : IProductService
    {
        public Task<ProductDetails?> GetByIdAsync(
            int productId,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ProductDetails? product = productId switch
            {
                1 => new ProductDetails(1, "Coffee", 3.25m, 10),
                2 => new ProductDetails(2, "Unavailable tea", 2m, 0),
                _ => null
            };
            return Task.FromResult(product);
        }
    }
}
