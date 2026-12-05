namespace UcpIntegrator.Infrastructure.IntegrationTests.Connectors.WooCommerce;

/// <summary>
/// A test against a running WordPress + WooCommerce + companion plugin (backend/ucp-integrator-woocommerce-plugin/dev).
/// Skipped unless <c>UCP_WOO_URL</c> names the shop; <c>UCP_WOO_SECRET</c> overrides the dev shop's shared secret.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class LiveWooCommerceFactAttribute : FactAttribute
{
    public const string UrlVariable = "UCP_WOO_URL";

    public LiveWooCommerceFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(UrlVariable)))
        {
            Skip = $"Set {UrlVariable} to a WooCommerce shop with the companion plugin (see backend/ucp-integrator-woocommerce-plugin/dev).";
        }
    }

    public static string Url => Environment.GetEnvironmentVariable(UrlVariable)!.TrimEnd('/');

    public static string Secret => Environment.GetEnvironmentVariable("UCP_WOO_SECRET") is { Length: > 0 } secret
        ? secret
        : "ucp-woo-dev-secret-0123456789abcdef0123456789";
}
