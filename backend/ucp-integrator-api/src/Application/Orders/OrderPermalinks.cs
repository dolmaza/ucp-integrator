using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Store;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Domain.Orders;

namespace UcpIntegrator.Application.Orders;

/// <summary>
/// Where an order lives for the buyer when the platform gave it no page: the storefront, else the gateway's own
/// "return to your assistant" page (<see cref="GatewayRoutes.PaymentReturnPath"/>).
/// </summary>
internal sealed class OrderPermalinks(StoreSettingsProvider store, IOptions<UcpOptions> options)
{
    public async Task<string> ForAsync(Order order, CancellationToken cancellationToken) =>
        order.Url
        ?? (await store.CurrentAsync(cancellationToken)).Profile.StorefrontUrl
        ?? $"{GatewayOrigin(options.Value)}{GatewayRoutes.PaymentReturnPath}/{Uri.EscapeDataString(order.CheckoutSessionId.Value)}";

    /// <summary>The gateway's public origin; outside a request only configuration knows it.</summary>
    public static string GatewayOrigin(UcpOptions options) =>
        string.IsNullOrWhiteSpace(options.PublicBaseUrl) ? "http://localhost:8080" : options.PublicBaseUrl.TrimEnd('/');
}
