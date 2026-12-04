namespace UcpIntegrator.MockShop;

internal sealed class WebhookOptions
{
    /// <summary>Where order status changes are POSTed; none are sent when empty.</summary>
    public string? Url { get; init; }

    public string Secret { get; init; } = "mock-shop-webhook-secret";
}
