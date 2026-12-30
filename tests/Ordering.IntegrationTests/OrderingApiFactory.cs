using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using Ordering.Infrastructure.Data;
using Ordering.Application.Interfaces;
using EShop.Contracts.Events;

namespace Ordering.IntegrationTests;

public sealed class OrderingApiFactory : WebApplicationFactory<Program>
{
    private readonly Microsoft.Data.Sqlite.SqliteConnection _connection = new("Data Source=:memory:");

    public OrderingApiFactory()
    {
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:OrderingConnection"] = "Data Source=ordering-tests;",
                ["CatalogApi:BaseUrl"] = "https://catalog.test/",
                ["RabbitMq:HostName"] = "localhost",
                ["RabbitMq:Port"] = "5672",
                ["RabbitMq:UserName"] = "test-user",
                ["RabbitMq:Password"] = "test-password",
                ["RabbitMq:ExchangeName"] = "order.events",
                ["Jwt:Issuer"] = OrderingApiTestTokens.Issuer,
                ["Jwt:Audience"] = OrderingApiTestTokens.Audience,
                ["Jwt:SigningKey"] = OrderingApiTestTokens.SigningKey,
                ["Jwt:AccessTokenLifetime"] = "00:15:00"
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IIntegrationEventPublisher>();
            services.AddSingleton<IIntegrationEventPublisher, TestIntegrationEventPublisher>();

            services.RemoveAll<IDbContextOptionsConfiguration<OrderingDbContext>>();
            services.RemoveAll<DbContextOptions<OrderingDbContext>>();
            services.RemoveAll<OrderingDbContext>();
            services.RemoveAll<IDbContextFactory<OrderingDbContext>>();
            services.AddDbContextFactory<OrderingDbContext>(options => options.UseSqlite(_connection));
            services.RemoveAll<IHostedService>();

            services.RemoveAll<IHttpClientFactory>();
            services.AddHttpClient<Ordering.Application.Interfaces.IProductService,
                    Ordering.Infrastructure.Services.CatalogProductService>(client =>
                {
                    client.BaseAddress = new Uri("https://catalog.test/");
                })
                .ConfigurePrimaryHttpMessageHandler(() => new CatalogHandler());
        });
    }

    public void EnsureDatabaseCreated()
    {
        using var scope = Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<OrderingDbContext>()
            .Database.EnsureCreated();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _connection.Dispose();
        }

        base.Dispose(disposing);
    }

    private sealed class CatalogHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var productId = int.Parse(request.RequestUri!.Segments[^1]);
            var response = productId switch
            {
                1 => Json(HttpStatusCode.OK, """{"id":1,"name":"Coffee","price":3.25,"stock":10}"""),
                2 => Json(HttpStatusCode.OK, """{"id":2,"name":"Tea","price":2.00,"stock":1}"""),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound)
            };
            return Task.FromResult(response);
        }

        private static HttpResponseMessage Json(HttpStatusCode statusCode, string content) => new(statusCode)
        {
            Content = new StringContent(content, Encoding.UTF8, "application/json")
        };
    }

    private sealed class TestIntegrationEventPublisher : IIntegrationEventPublisher
    {
        public Task PublishAsync(OrderCreatedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        public Task PublishAsync(InventoryReservationRequestedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        public Task PublishAsync(PaymentAuthorizationRequestedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        public Task PublishAsync(InventoryReleaseRequestedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }
    }
}

internal static class OrderingApiTestTokens
{
    public const string Issuer = "ordering-api-test-issuer";

    public const string Audience = "ordering-api-test-audience";

    public const string SigningKey = "ordering-api-integration-test-key-with-more-than-32-bytes";

    public static string Create(string? customerId)
    {
        var claims = customerId is null
            ? Array.Empty<Claim>()
            : [new Claim(ClaimTypes.NameIdentifier, customerId)];
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)),
            SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            Issuer,
            Audience,
            claims,
            DateTime.UtcNow.AddMinutes(-1),
            DateTime.UtcNow.AddMinutes(5),
            credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
