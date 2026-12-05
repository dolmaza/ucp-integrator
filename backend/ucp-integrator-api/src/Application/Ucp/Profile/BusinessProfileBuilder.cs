using System.Text.Json.Nodes;
using UcpIntegrator.Application.Payments;
using UcpIntegrator.Application.SigningKeys.Dtos;
using UcpIntegrator.Application.Ucp.Models.Profile;
using UcpIntegrator.Domain.Connectors.Manifest;

namespace UcpIntegrator.Application.Ucp.Profile;

/// <summary>Builds the <c>/.well-known/ucp</c> document.</summary>
public static class BusinessProfileBuilder
{
    public const string RestPath = "/ucp/v1";

    /// <summary>The MCP binding of the same service: one Streamable HTTP endpoint for every tool.</summary>
    public const string McpPath = "/ucp/mcp";

    /// <param name="publicBaseUrl">The gateway's public origin, without a trailing slash.</param>
    /// <param name="signingKeys">The keys to publish: the active one and those still in their grace period.</param>
    /// <param name="paymentHandlers">The handlers to advertise (<see cref="PaymentHandlers.Offered"/>).</param>
    /// <param name="identityLinking">Whether identity linking is live, and so advertised.</param>
    public static BusinessProfileDocument Build(
        string publicBaseUrl, ConnectorManifest? manifest, IEnumerable<SigningKeyDto> signingKeys, IEnumerable<OfferedHandler>? paymentHandlers = null,
        bool identityLinking = false)
    {
        var capabilities = BusinessCapabilities.For(manifest, identityLinking);
        var services = capabilities.Count == 0
            ? new Dictionary<string, IReadOnlyList<ServiceDeclaration>>()
            : new Dictionary<string, IReadOnlyList<ServiceDeclaration>>
            {
                [UcpProtocol.ShoppingService] =
                [
                    new(
                        UcpProtocol.Version,
                        UcpProtocol.SpecUrl("overview"),
                        "rest",
                        publicBaseUrl.TrimEnd('/') + RestPath,
                        UcpProtocol.SchemaUrl("services/shopping/rest.openapi.json")),
                    new(
                        UcpProtocol.Version,
                        UcpProtocol.SpecUrl("overview"),
                        "mcp",
                        publicBaseUrl.TrimEnd('/') + McpPath,
                        UcpProtocol.SchemaUrl("services/shopping/mcp.openrpc.json")),
                ],
            };

        return new BusinessProfileDocument(
            new ProfileMetadata(
                UcpProtocol.Version,
                services,
                capabilities.ToDictionary(c => c.Key, IReadOnlyList<CapabilityDeclaration> (c) => [c.Value], StringComparer.Ordinal),
                capabilities.Count == 0 ? new Dictionary<string, IReadOnlyList<object>>() : PaymentHandlers.ToWire(paymentHandlers ?? [])),
            [.. signingKeys.Select(Jwk)]);
    }

    /// <summary>A public JWK (profile.json, jwk_public_key); <c>kid</c> is its RFC 7638 thumbprint.</summary>
    public static JsonObject Jwk(SigningKeyDto key) => new()
    {
        ["kid"] = key.KeyId,
        ["kty"] = "EC",
        ["crv"] = key.Curve,
        ["x"] = key.X,
        ["y"] = key.Y,
        ["alg"] = key.Algorithm,
        ["use"] = "sig",
    };
}
