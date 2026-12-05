using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Orders;
using UcpIntegrator.Application.Abstractions.Webhooks;
using UcpIntegrator.Application.Orders;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Webhooks;
using UcpIntegrator.Domain.Orders;
using UcpIntegrator.Domain.Webhooks;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Outbound;
using UcpIntegrator.Infrastructure.Messaging;
using UcpIntegrator.Infrastructure.ReadServices;
using UcpIntegrator.Infrastructure.Webhooks;

namespace UcpIntegrator.Infrastructure.Orders;

internal static class OrderServiceCollectionExtensions
{
    /// <summary>Orders after checkout, their webhooks to agents, the platform's webhooks to us, and the outbox (PLAN Phase 6).</summary>
    public static IServiceCollection AddOrders(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<OrderOptions>(configuration.GetSection(OrderOptions.SectionName));
        services.Configure<WebhookOptions>(configuration.GetSection(WebhookOptions.SectionName));
        services.Configure<PlatformWebhookOptions>(configuration.GetSection(PlatformWebhookOptions.SectionName));

        services.AddScoped<IOutbox, Outbox>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IOrderPollCursorStore, OrderPollCursorStore>();
        services.AddScoped<IPlatformWebhookVerifier, PlatformWebhookVerifier>();
        services.AddScoped<IWebhookDeliveryRepository, WebhookDeliveryRepository>();
        services.AddScoped<IWebhookPayloadStore, WebhookPayloadStore>();
        services.AddScoped<IWebhookDeliveryReadService, WebhookDeliveryReadService>();
        services.AddScoped<IWebhookSender, WebhookSender>();
        services.AddHttpClient(WebhookSender.ClientName, client => client.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(provider => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                UseProxy = false,
                AutomaticDecompression = DecompressionMethods.None,
                ConnectTimeout = TimeSpan.FromSeconds(3),
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                ConnectCallback = NetworkGuard.ConnectCallback(
                    provider.GetRequiredService<IOptions<UcpOptions>>().Value.AllowInsecureProfileUrls),
            })
            .RemoveAllLoggers();
        return services;
    }
}
