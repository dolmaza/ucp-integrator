using System.Text.Json.Nodes;
using UcpIntegrator.Application.SigningKeys.Dtos;
using UcpIntegrator.Application.Ucp.Models.Profile;
using UcpIntegrator.Domain.Connectors.Manifest;

namespace UcpIntegrator.Application.Ucp.Profile;

/// <summary>Builds the <c>/.well-known/ucp</c> document.</summary>
public static class BusinessProfileBuilder
{
    public const string RestPath = "/ucp/v1";

    /// <param name="publicBaseUrl">The gateway's public origin, without a trailing slash.</param>
    /// <param name="signingKeys">The keys to publish: the active one and those still in their grace period.</param>
    public static BusinessProfileDocument Build(string publicBaseUrl, ConnectorManifest? manifest, IEnumerable<SigningKeyDto> signingKeys)
    {
        var capabilities = BusinessCapabilities.For(manifest);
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
                ],
            };

        // Payment handlers arrive with the payment paths (PLAN Phase 5).
        return new BusinessProfileDocument(
            new ProfileMetadata(
                UcpProtocol.Version,
                services,
                capabilities.ToDictionary(c => c.Key, IReadOnlyList<CapabilityDeclaration> (c) => [c.Value], StringComparer.Ordinal),
                new Dictionary<string, IReadOnlyList<object>>()),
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
