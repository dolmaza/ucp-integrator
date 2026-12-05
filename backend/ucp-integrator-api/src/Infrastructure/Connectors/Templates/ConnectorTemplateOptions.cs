namespace UcpIntegrator.Infrastructure.Connectors.Templates;

public sealed class ConnectorTemplateOptions
{
    public const string SectionName = "Connectors:Templates";

    /// <summary>Where this gateway reaches the reference mock shop; filled into the mock-shop template's base URL.</summary>
    public string MockShopBaseUrl { get; init; } = "http://localhost:5080";

    /// <summary>The WooCommerce shop's site URL (without <c>/wp-json</c>), filled into the WooCommerce template's base URL.</summary>
    public string WooCommerceBaseUrl { get; init; } = "https://shop.example.com";
}
