using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace UcpIntegrator.Api.EndToEndTests.Ucp;

/// <summary>A Streamable HTTP MCP client, as far as the tests need one: one JSON-RPC message per POST.</summary>
internal static class McpJsonClient
{
    public const string Endpoint = "/ucp/mcp";

    private static int _nextId;

    public static async Task<(HttpResponseMessage Response, JsonObject Body)> RpcAsync(this HttpClient client, JsonNode message)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = new StringContent(message.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response, text.Length == 0 ? [] : JsonNode.Parse(text)!.AsObject());
    }

    public static Task<(HttpResponseMessage Response, JsonObject Body)> CallAsync(this HttpClient client, string method, JsonObject? parameters = null) =>
        client.RpcAsync(new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = Interlocked.Increment(ref _nextId),
            ["method"] = method,
            ["params"] = parameters,
        });

    /// <summary>A <c>tools/call</c> as <paramref name="profile"/>; <paramref name="arguments"/> gets the <c>meta</c>.</summary>
    public static Task<(HttpResponseMessage Response, JsonObject Body)> ToolAsync(
        this HttpClient client, string profile, string tool, JsonObject arguments, string? idempotencyKey = null)
    {
        var meta = new JsonObject { ["ucp-agent"] = new JsonObject { ["profile"] = profile } };
        // Every state-changing tool carries a key; a test that does not care which gets a fresh one.
        idempotencyKey ??= tool.StartsWith("get_", StringComparison.Ordinal) || tool.EndsWith("_catalog", StringComparison.Ordinal)
            ? UcpJsonClient.NoKey
            : Guid.NewGuid().ToString();
        if (idempotencyKey.Length > 0)
        {
            meta["idempotency-key"] = idempotencyKey;
        }

        arguments["meta"] = meta;
        return client.CallAsync("tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments });
    }

    /// <summary>The UCP payload of a successful tool result.</summary>
    public static JsonObject Structured(this JsonObject body) =>
        body["result"]?["structuredContent"]?.AsObject() ?? throw new InvalidOperationException("Not a tool result: " + body.ToJsonString());
}
