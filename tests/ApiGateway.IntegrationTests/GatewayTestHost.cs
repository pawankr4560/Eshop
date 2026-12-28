using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace ApiGateway.IntegrationTests;

public sealed class GatewayTestHost : IAsyncDisposable
{
    private readonly WebApplication _downstream;
    private readonly GatewayApiFactory _factory;

    private GatewayTestHost(WebApplication downstream, GatewayApiFactory factory, HttpClient client)
    {
        _downstream = downstream;
        _factory = factory;
        Client = client;
    }

    public HttpClient Client { get; }

    public static async Task<GatewayTestHost> StartAsync(
        int globalPermitLimit = 100,
        int authenticationPermitLimit = 20)
    {
        var downstreamBuilder = WebApplication.CreateBuilder();
        downstreamBuilder.WebHost.UseUrls("http://127.0.0.1:0");
        var downstream = downstreamBuilder.Build();
        downstream.MapMethods("/{**path}", ["GET", "POST", "PUT", "PATCH", "DELETE", "OPTIONS"],
            (HttpContext context) => Results.Json(new DownstreamResponse(
                context.Request.Path.Value ?? "/",
                context.Request.Headers.Authorization.ToString())));
        await downstream.StartAsync();

        var server = downstream.Services.GetRequiredService<IServer>();
        var address = server.Features.Get<IServerAddressesFeature>()?.Addresses.SingleOrDefault()
            ?? throw new InvalidOperationException("The downstream test server did not expose its bound address.");

        var factory = new GatewayApiFactory(address, globalPermitLimit, authenticationPermitLimit);
        return new GatewayTestHost(downstream, factory, factory.CreateClient());
    }

    public HttpClient CreateAuthenticatedClient(string userId)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", GatewayTestTokens.Create(userId));
        return client;
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _factory.DisposeAsync();
        await _downstream.StopAsync();
        await _downstream.DisposeAsync();
    }
}

internal sealed record DownstreamResponse(string Path, string Authorization);
