using System.Text.Json.Nodes;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Connectors;

/// <summary>One operation of a full test run recorded against the mock shop (Fixtures/mock-shop-exchanges.json).</summary>
public sealed record RecordedExchanges(
    string OperationKey,
    JsonObject Input,
    string Method,
    string Path,
    string Query,
    JsonNode? RequestBody,
    int Status,
    JsonNode ResponseBody,
    JsonNode Output)
{
    public static IReadOnlyList<RecordedExchanges> All { get; } = Load();

    private static List<RecordedExchanges> Load()
    {
        var file = System.IO.Path.Combine(AppContext.BaseDirectory, "Connectors", "Fixtures", "mock-shop-exchanges.json");
        var root = JsonNode.Parse(File.ReadAllText(file))!;
        return
        [
            .. root["exchanges"]!.AsArray().Select(e => new RecordedExchanges(
                (string)e!["operationKey"]!,
                e["input"]!.AsObject(),
                (string)e["request"]!["method"]!,
                (string)e["request"]!["path"]!,
                (string)e["request"]!["query"]!,
                e["request"]!["body"],
                (int)e["response"]!["status"]!,
                e["response"]!["body"]!,
                e["output"]!)),
        ];
    }
}
