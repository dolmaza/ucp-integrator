using UcpIntegrator.Application.Ucp.Models.Profile;
using UcpIntegrator.Domain.Connectors.Manifest;

namespace UcpIntegrator.Application.Ucp.Profile;

/// <summary>Builds the <c>/.well-known/ucp</c> document.</summary>
public static class BusinessProfileBuilder
{
    public const string RestPath = "/ucp/v1";

    /// <param name="publicBaseUrl">The gateway's public origin, without a trailing slash.</param>
    public static BusinessProfileDocument Build(string publicBaseUrl, ConnectorManifest? manifest)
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

        // Payment handlers arrive with the payment paths (PLAN Phase 5); signing keys with agent security (Phase 4).
        return new BusinessProfileDocument(
            new ProfileMetadata(
                UcpProtocol.Version,
                services,
                capabilities.ToDictionary(c => c.Key, IReadOnlyList<CapabilityDeclaration> (c) => [c.Value], StringComparer.Ordinal),
                new Dictionary<string, IReadOnlyList<object>>()),
            []);
    }
}
