using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;

namespace UcpIntegrator.Api.EndToEndTests.Ucp;

/// <summary>The vendored official UCP schemas (contracts/ucp), for checking responses against the protocol.</summary>
public static class UcpSchemas
{
    public const string Profile = "https://ucp.dev/schemas/profile.json#/$defs/business_schema";
    public const string Checkout = "https://ucp.dev/schemas/shopping/checkout.json";
    public const string CheckoutWithFulfillment = "https://ucp.dev/schemas/shopping/fulfillment.json#/$defs/dev.ucp.shopping.checkout";
    public const string CheckoutWithDiscount = "https://ucp.dev/schemas/shopping/discount.json#/$defs/dev.ucp.shopping.checkout";
    public const string Cart = "https://ucp.dev/schemas/shopping/cart.json";
    public const string Order = "https://ucp.dev/schemas/shopping/order.json";
    public const string ErrorResponse = "https://ucp.dev/schemas/common/types/error_response.json";
    public const string SearchResponse = "https://ucp.dev/schemas/shopping/catalog_search.json#/$defs/search_response";
    public const string LookupResponse = "https://ucp.dev/schemas/shopping/catalog_lookup.json#/$defs/lookup_response";
    public const string GetProductResponse = "https://ucp.dev/schemas/shopping/catalog_lookup.json#/$defs/get_product_response";

    private static readonly SchemaRegistry Registry = Load();

    /// <summary>Asserts <paramref name="document"/> is valid against every one of <paramref name="schemaUris"/>.</summary>
    public static void ShouldConform(this JsonNode document, params string[] schemaUris)
    {
        foreach (var uri in schemaUris)
        {
            var schema = JsonSchema.FromText(JsonSerializer.Serialize(new Dictionary<string, string> { ["$ref"] = uri }), new BuildOptions { SchemaRegistry = Registry });
            var result = schema.Evaluate(JsonElement.Parse(document.ToJsonString()), new EvaluationOptions { OutputFormat = OutputFormat.List });
            result.IsValid.Should().BeTrue($"the response must conform to {uri}: {Describe(result)}\n{document.ToJsonString()}");
        }
    }

    private static string Describe(EvaluationResults result) =>
        string.Join("; ", (result.Details ?? []).Where(d => d.Errors is { Count: > 0 })
            .SelectMany(d => d.Errors!.Select(e => $"{d.InstanceLocation} {e.Key}: {e.Value}")).Take(10));

    private static SchemaRegistry Load()
    {
        var registry = new SchemaRegistry();
        var root = Path.Combine(AppContext.BaseDirectory, "Contracts");
        foreach (var file in Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories)
                     .Where(f => f.Contains($"{Path.DirectorySeparatorChar}schemas{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            registry.Register(JsonSchema.FromFile(file, new BuildOptions { SchemaRegistry = registry }));
        }

        return registry;
    }
}
