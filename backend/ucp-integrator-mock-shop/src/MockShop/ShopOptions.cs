namespace UcpIntegrator.MockShop;

internal sealed class ShopOptions
{
    public const string SectionName = "MockShop";

    /// <summary>Required in the <c>X-Api-Key</c> header of every <c>/api</c> call.</summary>
    public string ApiKey { get; init; } = "mock-shop-dev-key";

    /// <summary>The browser-reachable address, used in hosted payment page links.</summary>
    public string PublicBaseUrl { get; init; } = "http://localhost:5080";

    public WebhookOptions Webhooks { get; init; } = new();
}
