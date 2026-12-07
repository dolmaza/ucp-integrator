using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using UcpIntegrator.Api.Ucp;
using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Negotiation;
using UcpIntegrator.Application.Ucp.Profile;

namespace UcpIntegrator.Api.Mcp;

/// <summary>
/// The UCP shopping service over MCP (Streamable HTTP, stateless): one JSON-RPC message per POST, answered with one
/// JSON response. <c>initialize</c>, <c>ping</c> and <c>tools/list</c> are discovery and need no agent;
/// <c>tools/call</c> runs the same <see cref="UcpPipeline"/> as REST, the agent named by <c>meta["ucp-agent"]</c>,
/// with the HTTP request (signature, Content-Digest, bearer token) verified as received.
/// </summary>
internal sealed partial class McpServer(UcpPipeline pipeline, IActiveConnector connector, IOptions<UcpOptions> options, ILogger<McpServer> logger)
{
    public const string ProtocolVersionHeader = "MCP-Protocol-Version";

    /// <summary>The MCP revisions this server speaks, newest first.</summary>
    public static readonly IReadOnlyList<string> ProtocolVersions = ["2025-11-25", "2025-06-18", "2025-03-26"];

    private static readonly string ServerVersion =
        typeof(McpServer).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    public async Task<IResult> HandleAsync(HttpContext http)
    {
        UcpPipeline.EchoRequestId(http);
        var request = http.Request;

        if (!OriginAllowed(request))
        {
            return Reply(StatusCodes.Status403Forbidden, JsonRpc.Error(null, JsonRpc.InvalidRequest, "Cross-origin requests are not accepted."));
        }

        if (request.Headers[ProtocolVersionHeader].ToString() is { Length: > 0 } announced && !ProtocolVersions.Contains(announced))
        {
            return Reply(StatusCodes.Status400BadRequest, JsonRpc.Error(null, JsonRpc.InvalidRequest, $"MCP protocol version {announced} is not supported."));
        }

        var body = await UcpPipeline.ReadBodyAsync(request, http.RequestAborted);
        if (body is null)
        {
            return Reply(StatusCodes.Status400BadRequest, JsonRpc.Error(null, JsonRpc.InvalidRequest, "The request body is too large.",
                Data(UcpErrorCodes.RequestTooLarge, "The request body is too large.")));
        }

        JsonNode? message;
        try
        {
            message = JsonNode.Parse(body);
        }
        catch (JsonException)
        {
            return Reply(StatusCodes.Status400BadRequest, JsonRpc.Error(null, JsonRpc.ParseError, "The body is not valid JSON."));
        }

        if (message is JsonArray)
        {
            return Reply(StatusCodes.Status400BadRequest, JsonRpc.Error(null, JsonRpc.InvalidRequest, "JSON-RPC batches are not supported."));
        }

        if (message is not JsonObject envelope || envelope["jsonrpc"]?.GetValueKind() != JsonValueKind.String
                                                || envelope["jsonrpc"]!.GetValue<string>() != "2.0")
        {
            return Reply(StatusCodes.Status400BadRequest, JsonRpc.Error(null, JsonRpc.InvalidRequest, "Expected a JSON-RPC 2.0 message."));
        }

        var id = envelope["id"];
        var method = envelope["method"] is JsonValue m && m.GetValueKind() == JsonValueKind.String ? m.GetValue<string>() : null;

        // Notifications and responses to server requests (none are sent) are accepted without an answer.
        if (method is null || !envelope.ContainsKey("id"))
        {
            return method is null && envelope.ContainsKey("id") && !envelope.ContainsKey("result") && !envelope.ContainsKey("error")
                ? Reply(StatusCodes.Status400BadRequest, JsonRpc.Error(id, JsonRpc.InvalidRequest, "A request must name a method."))
                : Results.StatusCode(StatusCodes.Status202Accepted);
        }

        if (id is not JsonValue idValue || idValue.GetValueKind() is not (JsonValueKind.String or JsonValueKind.Number))
        {
            return Reply(StatusCodes.Status400BadRequest, JsonRpc.Error(null, JsonRpc.InvalidRequest, "The id must be a string or a number."));
        }

        var parameters = envelope["params"] as JsonObject;
        return method switch
        {
            "initialize" => Reply(StatusCodes.Status200OK, JsonRpc.Result(id, Initialize(parameters))),
            "ping" => Reply(StatusCodes.Status200OK, JsonRpc.Result(id, new JsonObject())),
            "tools/list" => Reply(StatusCodes.Status200OK, JsonRpc.Result(id, await ListToolsAsync(http.RequestAborted))),
            "tools/call" => await CallToolAsync(http, body, id, parameters),
            _ => Reply(StatusCodes.Status200OK, JsonRpc.Error(id, JsonRpc.MethodNotFound, $"Method {method} is not supported.")),
        };
    }

    private static JsonObject Initialize(JsonObject? parameters)
    {
        var requested = parameters?["protocolVersion"] is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;
        return new JsonObject
        {
            ["protocolVersion"] = requested is not null && ProtocolVersions.Contains(requested) ? requested : ProtocolVersions[0],
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject { ["listChanged"] = false } },
            ["serverInfo"] = new JsonObject { ["name"] = "ucp-integrator", ["title"] = "UCP shopping service", ["version"] = ServerVersion },
            ["instructions"] =
                $"Universal Commerce Protocol {UcpProtocol.Version} shopping service. Every tools/call carries arguments.meta[\"ucp-agent\"].profile " +
                "naming your platform profile; sign the HTTP request (RFC 9421) as you would over REST. Results are in structuredContent.",
        };
    }

    /// <summary>The tools of the capabilities the published connector supports; nothing is listed that it cannot do.</summary>
    private async Task<JsonObject> ListToolsAsync(CancellationToken cancellationToken)
    {
        var ports = await connector.GetAsync(cancellationToken);
        var offered = BusinessCapabilities.For(ports?.Manifest);
        var tools = new JsonArray();
        foreach (var tool in UcpTools.All.Where(t => offered.ContainsKey(t.Route.Capability)))
        {
            tools.Add(tool.Definition());
        }

        return new JsonObject { ["tools"] = tools };
    }

    private async Task<IResult> CallToolAsync(HttpContext http, byte[] body, JsonNode id, JsonObject? parameters)
    {
        if (parameters?["name"] is not JsonValue nameValue || nameValue.GetValueKind() != JsonValueKind.String)
        {
            return InvalidParams(id, "params.name must name a tool.");
        }

        var tool = UcpTools.Find(nameValue.GetValue<string>());
        if (tool is null)
        {
            return InvalidParams(id, $"Unknown tool: {nameValue.GetValue<string>()}.");
        }

        if (parameters["arguments"] is not JsonObject arguments)
        {
            return InvalidParams(id, "params.arguments must be an object.");
        }

        var meta = arguments["meta"] as JsonObject;
        if (arguments.ContainsKey("meta") && meta is null)
        {
            return InvalidParams(id, "arguments.meta must be an object.");
        }

        if (!TryAgentHeader(http.Request, meta, out var agentHeader, out var agentProblem))
        {
            return InvalidParams(id, agentProblem!);
        }

        string? resourceId = null;
        if (tool.TakesId)
        {
            if (arguments["id"] is not JsonValue idArg || idArg.GetValueKind() != JsonValueKind.String || idArg.GetValue<string>().Length == 0)
            {
                return InvalidParams(id, $"{tool.Name} needs arguments.id.");
            }

            resourceId = idArg.GetValue<string>();
        }

        var payload = ReadOnlyMemory<byte>.Empty;
        if (tool.Payload is not null)
        {
            if (arguments[tool.Payload] is not JsonObject payloadObject)
            {
                return InvalidParams(id, $"{tool.Name} needs arguments.{tool.Payload} as an object.");
            }

            payload = Encoding.UTF8.GetBytes(payloadObject.ToJsonString());
        }

        if (!TryIdempotencyKey(http.Request, meta, out var key, out var keyProblem))
        {
            return InvalidParams(id, keyProblem!);
        }

        if (tool.RequiresIdempotencyKey && key.Length == 0)
        {
            return InvalidParams(id, $"{tool.Name} needs arguments.meta[\"idempotency-key\"].");
        }

        var call = new UcpCall(
            HttpMessageViews.From(http.Request, body, options.Value.PublicBaseUrl),
            agentHeader,
            http.Request.Headers.Authorization,
            key,
            $"mcp\n{tool.Name}\n{resourceId}",
            payload,
            $"{http.Request.Scheme}://{http.Request.Host}",
            UcpCall.Mcp)
        {
            RequestId = http.Response.Headers[UcpHeaders.RequestId].ToString(),
        };

        UcpHttpResponse answer;
        try
        {
            answer = await tool.Invoke(new McpToolCall(pipeline, call, resourceId, http));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            ToolFailed(logger, exception, tool.Name);
            return Reply(StatusCodes.Status500InternalServerError, JsonRpc.Error(id, JsonRpc.InternalError, "An unexpected error occurred.",
                Data("internal_error", "An unexpected error occurred.")));
        }

        return Wrap(id, answer);
    }

    /// <summary>
    /// A UCP answer as JSON-RPC: a resource or business outcome (messages included) is a tool result with the payload in
    /// <c>structuredContent</c>; a protocol refusal is a JSON-RPC error with the same HTTP status REST would send.
    /// </summary>
    private static UcpHttpResponse Wrap(JsonNode id, UcpHttpResponse answer)
    {
        var payload = JsonNode.Parse(answer.Body)!.AsObject();
        if (answer.StatusCode < StatusCodes.Status400BadRequest)
        {
            var result = new JsonObject
            {
                ["structuredContent"] = payload,
                ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = Encoding.UTF8.GetString(answer.Body) }),
                ["isError"] = false,
            };
            return Reply(StatusCodes.Status200OK, JsonRpc.Result(id, result));
        }

        var (code, content) = Describe(payload);
        var data = Data(code, content);
        if (payload["continue_url"] is { } continueUrl)
        {
            data["continue_url"] = continueUrl.DeepClone();
        }

        TimeSpan? retryAfter = answer.RetryAfter ?? (answer.StatusCode == StatusCodes.Status503ServiceUnavailable ? TimeSpan.FromSeconds(5) : null);
        if (retryAfter is { } wait)
        {
            data["retry_after"] = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds));
        }

        var bytes = JsonSerializer.SerializeToUtf8Bytes(JsonRpc.Error(id, RpcCode(answer.StatusCode, code), content, data));
        return new UcpHttpResponse(answer.StatusCode, bytes, RetryAfter: answer.RetryAfter) { Challenge = answer.Challenge };
    }

    /// <summary>
    /// The JSON-RPC code of a protocol error (overview, Error Codes): negotiation failures are -32001, a malformed request
    /// (a digest or algorithm problem included) -32600, an unexpected failure -32603, every other refusal -32000.
    /// The HTTP status stays the primary signal.
    /// </summary>
    private static int RpcCode(int status, string code) => code switch
    {
        UcpErrorCodes.InvalidProfileUrl or UcpErrorCodes.ProfileUnreachable or UcpErrorCodes.ProfileMalformed or UcpErrorCodes.VersionUnsupported
            => JsonRpc.UcpNegotiationError,
        _ when status == StatusCodes.Status400BadRequest => JsonRpc.InvalidRequest,
        _ when status >= StatusCodes.Status500InternalServerError && status != StatusCodes.Status503ServiceUnavailable => JsonRpc.InternalError,
        _ => JsonRpc.UcpProtocolError,
    };

    /// <summary>A protocol error is <c>{code, content}</c>; the identity challenge is a UCP body whose first message says why.</summary>
    private static (string Code, string Content) Describe(JsonObject payload)
    {
        if (payload["code"] is JsonValue code && payload["content"] is JsonValue content)
        {
            return (code.GetValue<string>(), content.GetValue<string>());
        }

        var first = payload["messages"] is JsonArray { Count: > 0 } messages ? messages[0] as JsonObject : null;
        return (first?["code"]?.GetValue<string>() ?? "internal_error", first?["content"]?.GetValue<string>() ?? "The request was refused.");
    }

    /// <summary>
    /// <c>meta["ucp-agent"]</c> as a <c>UCP-Agent</c> value. A header sent as well (and perhaps signed) must name the same profile.
    /// </summary>
    private static bool TryAgentHeader(HttpRequest request, JsonObject? meta, out string? header, out string? problem)
    {
        header = request.Headers[UcpHeaders.Agent];
        problem = null;
        if (meta?["ucp-agent"] is null)
        {
            return true;
        }

        if (meta["ucp-agent"] is not JsonObject agent || agent["profile"] is not JsonValue profile || profile.GetValueKind() != JsonValueKind.String)
        {
            problem = "arguments.meta[\"ucp-agent\"].profile must be a string.";
            return false;
        }

        var fromMeta = $"profile={SfString(profile.GetValue<string>())}";
        if (agent["version"] is JsonValue version && version.GetValueKind() == JsonValueKind.String)
        {
            fromMeta += $", version={SfString(version.GetValue<string>())}";
        }

        if (header is not null && UcpAgentHeader.TryParse(header, out var sent)
                               && !string.Equals(sent!.Profile, profile.GetValue<string>(), StringComparison.Ordinal))
        {
            problem = "The UCP-Agent header and arguments.meta[\"ucp-agent\"] name different profiles.";
            return false;
        }

        header = fromMeta;
        return true;
    }

    private static bool TryIdempotencyKey(HttpRequest request, JsonObject? meta, out string key, out string? problem)
    {
        var fromHeader = request.Headers[UcpHeaders.IdempotencyKey].ToString();
        problem = null;
        key = fromHeader;
        if (meta?["idempotency-key"] is not { } node)
        {
            return true;
        }

        if (node is not JsonValue value || value.GetValueKind() != JsonValueKind.String)
        {
            problem = "arguments.meta[\"idempotency-key\"] must be a string.";
            return false;
        }

        key = value.GetValue<string>();
        if (fromHeader.Length > 0 && !string.Equals(fromHeader, key, StringComparison.Ordinal))
        {
            problem = "The Idempotency-Key header and arguments.meta[\"idempotency-key\"] differ.";
            return false;
        }

        return true;
    }

    /// <summary>
    /// Agents call from servers, which send no <c>Origin</c>. A browser does; it is accepted only from this gateway's own
    /// origin, so a web page cannot drive the endpoint from a visitor's network (MCP, Streamable HTTP security).
    /// </summary>
    private bool OriginAllowed(HttpRequest request)
    {
        var origin = request.Headers.Origin.ToString();
        if (origin.Length == 0)
        {
            return true;
        }

        var own = string.IsNullOrWhiteSpace(options.Value.PublicBaseUrl) ? $"{request.Scheme}://{request.Host}" : options.Value.PublicBaseUrl;
        return Uri.TryCreate(own, UriKind.Absolute, out var ownUri) && Uri.TryCreate(origin, UriKind.Absolute, out var originUri)
               && Uri.Compare(ownUri, originUri, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;
    }

    private static string SfString(string value) => $"\"{value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";

    private static JsonObject Data(string code, string content) => new() { ["code"] = code, ["content"] = content };

    private static UcpHttpResponse InvalidParams(JsonNode id, string message) =>
        Reply(StatusCodes.Status200OK, JsonRpc.Error(id, JsonRpc.InvalidParams, message, Data(UcpErrorCodes.InvalidRequest, message)));

    private static UcpHttpResponse Reply(int status, JsonObject message) =>
        new UcpHttpResponse(status, JsonSerializer.SerializeToUtf8Bytes(message));

    [LoggerMessage(Level = LogLevel.Error, Message = "MCP tool {Tool} failed")]
    private static partial void ToolFailed(ILogger logger, Exception exception, string tool);
}
