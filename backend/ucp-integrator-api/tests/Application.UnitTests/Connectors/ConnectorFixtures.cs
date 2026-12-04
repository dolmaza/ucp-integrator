using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Application.UnitTests.Connectors;

/// <summary>
/// The bundled mock-shop template and the exchanges recorded from a full test run of it against the mock shop,
/// shared with the infrastructure tests.
/// </summary>
internal static class ConnectorFixtures
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static ConnectorDefinition MockShop { get; } = LoadTemplate();

    /// <summary>Recorded input and canonical output per operation key.</summary>
    public static IReadOnlyDictionary<string, (JsonObject Input, JsonNode Output)> Recorded { get; } = LoadRecording();

    private static ConnectorDefinition LoadTemplate()
    {
        var text = File.ReadAllText(Fixture("mock-shop.json")).Replace("${MOCK_SHOP_URL}", "http://shop.test", StringComparison.Ordinal);
        return JsonNode.Parse(text)!["definition"].Deserialize<ConnectorDefinition>(Json)!;
    }

    private static Dictionary<string, (JsonObject, JsonNode)> LoadRecording() =>
        JsonNode.Parse(File.ReadAllText(Fixture("mock-shop-exchanges.json")))!["exchanges"]!.AsArray()
            .ToDictionary(e => (string)e!["operationKey"]!, e => (e!["input"]!.AsObject(), e["output"]!));

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Connectors", "Fixtures", name);
}
