using UcpIntegrator.Application.Ucp.Signatures;

namespace UcpIntegrator.Api.Ucp;

/// <summary>One UCP operation as a transport hands it to <see cref="UcpPipeline"/>.</summary>
/// <param name="Message">The HTTP request exactly as received; agent admission verifies its signature and digest.</param>
/// <param name="AgentHeader">The <c>UCP-Agent</c> value: the header over REST, <c>meta["ucp-agent"]</c> over MCP.</param>
/// <param name="Authorization">The buyer's identity token, if any (identity linking).</param>
/// <param name="IdempotencyKey">The retry key, empty when none was sent.</param>
/// <param name="Operation">What the key is scoped to besides agent and buyer: method and path, or tool and resource id.</param>
/// <param name="Payload">The operation's JSON body: the REST body, or the MCP tool's payload argument.</param>
/// <param name="Origin">The origin the request reached, for the identity challenge's realm.</param>
/// <param name="Transport">The binding it came over, <c>rest</c> or <c>mcp</c>, as the audit log and metrics record it.</param>
internal sealed record UcpCall(
    HttpMessageView Message,
    string? AgentHeader,
    string? Authorization,
    string IdempotencyKey,
    string Operation,
    ReadOnlyMemory<byte> Payload,
    string Origin,
    string Transport = UcpCall.Rest)
{
    public const string Rest = "rest";
    public const string Mcp = "mcp";

    /// <summary>The <c>Request-Id</c> echoed on the answer, as the audit log records it.</summary>
    public string RequestId { get; init; } = string.Empty;
}
