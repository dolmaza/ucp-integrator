using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace UcpIntegrator.Api.Extensions;

public static class ReverseProxyExtensions
{
    public static IServiceCollection AddReverseProxySupport(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(ReverseProxyOptions.SectionName);
        services.Configure<ReverseProxyOptions>(section);
        var proxy = section.Get<ReverseProxyOptions>() ?? new();
        if (!proxy.Enabled)
        {
            return services;
        }

        if (proxy.KnownNetworks.Length == 0 && proxy.KnownProxies.Length == 0)
        {
            // Trusting forwarded headers from anyone lets a client pick its own IP and scheme.
            throw new InvalidOperationException(
                $"{ReverseProxyOptions.SectionName}:Enabled needs {nameof(ReverseProxyOptions.KnownNetworks)} or {nameof(ReverseProxyOptions.KnownProxies)}.");
        }

        services.Configure<ForwardedHeadersOptions>(o =>
        {
            // Host is left alone: Caddy passes the client's Host through, and X-Forwarded-Host is not trusted.
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            o.ForwardLimit = 1;
            o.KnownIPNetworks.Clear();
            o.KnownProxies.Clear();
            foreach (var network in proxy.KnownNetworks)
            {
                o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
            }

            foreach (var address in proxy.KnownProxies)
            {
                o.KnownProxies.Add(IPAddress.Parse(address));
            }
        });

        return services;
    }
}
