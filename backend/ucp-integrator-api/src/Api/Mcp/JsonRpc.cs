using System.Text.Json.Nodes;

namespace UcpIntegrator.Api.Mcp;

/// <summary>JSON-RPC 2.0 envelopes and the error codes the MCP binding answers with.</summary>
internal static class JsonRpc
{
    public const int ParseError = -32700;
    public const int InvalidRequest = -32600;
    public const int MethodNotFound = -32601;
    public const int InvalidParams = -32602;
    public const int InternalError = -32603;

    /// <summary>A UCP protocol refusal: agent authentication, admission, idempotency, a missing resource.</summary>
    public const int UcpProtocolError = -32000;

    /// <summary>A UCP discovery or negotiation failure: the agent's profile could not be used.</summary>
    public const int UcpNegotiationError = -32001;

    public static JsonObject Result(JsonNode? id, JsonNode result) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id?.DeepClone(),
        ["result"] = result,
    };

    public static JsonObject Error(JsonNode? id, int code, string message, JsonObject? data = null)
    {
        var error = new JsonObject { ["code"] = code, ["message"] = message };
        if (data is not null)
        {
            error["data"] = data;
        }

        return new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id?.DeepClone(),
            ["error"] = error,
        };
    }
}
