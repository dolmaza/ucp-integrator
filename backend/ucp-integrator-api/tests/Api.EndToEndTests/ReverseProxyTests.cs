using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using UcpIntegrator.Api.EndToEndTests.Infrastructure;

namespace UcpIntegrator.Api.EndToEndTests;

/// <summary>Behind Caddy (PLAN Phase 11): forwarded headers count only when they come from the known proxy.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class ReverseProxyTests(ApiFactory factory)
{
    private const string Proxy = "172.30.0.10";

    [Fact]
    public async Task ForwardedHeaders_FromTheKnownProxy_GiveTheClientsSchemeAndAddress()
    {
        var view = await ClientViewAsync(connectedFrom: Proxy);

        view.Scheme.Should().Be("https");
        view.RemoteIp.Should().Be("203.0.113.7");
    }

    [Fact]
    public async Task ForwardedHeaders_FromAnyoneElse_AreIgnored()
    {
        var view = await ClientViewAsync(connectedFrom: "198.51.100.20");

        view.Scheme.Should().Be("http");
        view.RemoteIp.Should().Be("198.51.100.20");
    }

    private async Task<ClientView> ClientViewAsync(string connectedFrom)
    {
        using var proxied = factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("ReverseProxy:Enabled", "true");
            b.UseSetting("ReverseProxy:KnownNetworks:0", "172.30.0.0/24");
            b.ConfigureServices(s => s.AddSingleton<IStartupFilter>(new ConnectFrom(IPAddress.Parse(connectedFrom))));
        });
        using var client = proxied.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, ProbeEndpoints.ClientViewRoute);
        request.Headers.Add("X-Forwarded-For", "203.0.113.7");
        request.Headers.Add("X-Forwarded-Proto", "https");

        using var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<ClientView>())!;
    }

    private sealed record ClientView(string Scheme, string? RemoteIp);

    /// <summary>The test server has no socket; this sets the address the request appears to come from.</summary>
    private sealed class ConnectFrom(IPAddress address) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((HttpContext context, RequestDelegate nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = address;
                return nextMiddleware(context);
            });
            next(app);
        };
    }
}
