using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Settings;
using UcpIntegrator.Application.Abstractions.Ucp;
using UcpIntegrator.Application.Checkout;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Domain.Carts;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Payments;
using UcpIntegrator.Domain.Shipping;
using UcpIntegrator.Domain.Store;
using UcpIntegrator.Infrastructure.Commerce;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Outbound;
using UcpIntegrator.Infrastructure.ReadServices;
using UcpIntegrator.Infrastructure.Shopping;

namespace UcpIntegrator.Infrastructure.Ucp;

internal static class UcpServiceCollectionExtensions
{
    public static IServiceCollection AddUcp(this IServiceCollection services, IConfiguration configuration)
    {
        // Outside Development the profile, the OAuth issuer and order links must not come from the request's Host header.
        services.AddOptions<UcpOptions>()
            .Bind(configuration.GetSection(UcpOptions.SectionName))
            .Validate<IHostEnvironment>(
                (o, env) => env.IsDevelopment() || IsHttpsOrigin(o.PublicBaseUrl),
                $"{UcpOptions.SectionName}:{nameof(UcpOptions.PublicBaseUrl)} must be the gateway's public https origin, e.g. https://agents.shop.ge (required outside Development).")
            // The flag switches off the SSRF guard on profile fetches and webhook deliveries: never outside Development.
            .Validate<IHostEnvironment>(
                (o, env) => env.IsDevelopment() || !o.AllowInsecureProfileUrls,
                $"{UcpOptions.SectionName}:{nameof(UcpOptions.AllowInsecureProfileUrls)} is a development switch and must not be set outside Development.")
            .ValidateOnStart();
        services.AddMemoryCache(o => o.SizeLimit = 64 * 1024 * 1024);

        services.AddSingleton<ActiveDefinitionCache>();
        services.AddScoped<IActiveConnector, ActiveConnector>();
        services.AddScoped<ICheckoutSessionRepository, CheckoutSessionRepository>();
        services.AddScoped<ICartSessionRepository, CartSessionRepository>();
        services.AddScoped<IStoreSettingsRepository, StoreSettingsRepository>();
        services.AddScoped<IShippingRuleSetRepository, ShippingRuleSetRepository>();
        services.AddScoped<IPaymentSettingsRepository, PaymentSettingsRepository>();
        services.AddScoped<IOrderSnapshotStore, OrderSnapshotStore>();
        services.AddScoped<ISettingsReadService, SettingsReadService>();

        services.AddSingleton<IPlatformProfileFetcher, PlatformProfileFetcher>();
        services.AddHttpClient(ProfileFetchLimits.ClientName, client => client.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(provider => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                UseProxy = false,
                AutomaticDecompression = DecompressionMethods.All,
                ConnectTimeout = TimeSpan.FromSeconds(3),
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                ConnectCallback = NetworkGuard.ConnectCallback(
                    provider.GetRequiredService<IOptions<UcpOptions>>().Value.AllowInsecureProfileUrls),
            })
            .RemoveAllLoggers();

        return services;
    }

    private static bool IsHttpsOrigin(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.AbsolutePath == "/" && string.IsNullOrEmpty(uri.Query);
}
