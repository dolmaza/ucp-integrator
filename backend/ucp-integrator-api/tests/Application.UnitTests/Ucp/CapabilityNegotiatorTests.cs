using System.Text.Json.Nodes;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Negotiation;
using UcpIntegrator.Application.Ucp.Profile;
using UcpIntegrator.Domain.Connectors.Manifest;
using UcpIntegrator.Application.UnitTests.Connectors;
using C = UcpIntegrator.Application.Ucp.UcpProtocol.Capabilities;

namespace UcpIntegrator.Application.UnitTests.Ucp;

public sealed class CapabilityNegotiatorTests
{
    private static readonly ConnectorManifest CompleteManifest =
        ConnectorManifest.From(ConnectorFixtures.MockShop);

    [Fact]
    public void Intersect_KeepsSharedCapabilitiesAtTheSameVersion()
    {
        var active = Negotiate(Platform(C.Checkout, C.Fulfillment, C.CatalogSearch));

        active.Keys.Should().BeEquivalentTo(C.Checkout, C.Fulfillment, C.CatalogSearch);
    }

    [Fact]
    public void Intersect_PrunesExtensionsWhoseParentIsNotShared()
    {
        var active = Negotiate(Platform(C.Fulfillment, C.BuyerIdentity, C.Discount, C.Cart));

        active.Keys.Should().BeEquivalentTo(C.Cart, C.Discount);
    }

    [Fact]
    public void Intersect_DropsCapabilitiesAtAnotherVersion()
    {
        var platform = new Dictionary<string, IReadOnlySet<string>> { [C.Checkout] = new HashSet<string> { "2025-01-01" } };

        Negotiate(platform).Should().BeEmpty();
    }

    [Fact]
    public void PlatformProfile_DropsEntriesWhoseSchemaIsNotBoundToTheirNamespace()
    {
        var document = JsonNode.Parse($$"""
            {
              "ucp": {
                "version": "{{UcpProtocol.Version}}",
                "capabilities": {
                  "dev.ucp.shopping.checkout": [{ "version": "{{UcpProtocol.Version}}", "schema": "https://ucp.dev/schemas/shopping/checkout.json" }],
                  "dev.ucp.shopping.cart": [{ "version": "{{UcpProtocol.Version}}", "schema": "https://evil.example/cart.json" }]
                }
              }
            }
            """);

        var profile = PlatformProfile.Parse(document);

        profile.IsSuccess.Should().BeTrue();
        profile.Value.CapabilityVersions.Keys.Should().Equal(C.Checkout);
    }

    [Fact]
    public void PlatformProfile_DropsEntriesWithoutASchema()
    {
        var document = JsonNode.Parse($$"""
            { "ucp": { "version": "{{UcpProtocol.Version}}", "capabilities": {
              "dev.ucp.shopping.checkout": [{ "version": "{{UcpProtocol.Version}}" }] } } }
            """);

        PlatformProfile.Parse(document).Value.CapabilityVersions.Should().BeEmpty();
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "ucp": { "version": "latest" } }""")]
    [InlineData("""{ "ucp": { "version": "2026-08-25", "capabilities": [] } }""")]
    public void PlatformProfile_RejectsMalformedDocuments(string json) =>
        PlatformProfile.Parse(JsonNode.Parse(json)).Error.Code.Should().Be(UcpErrorCodes.ProfileMalformed);

    [Fact]
    public void BusinessCapabilities_AreNoneWithoutACompleteConnector() =>
        BusinessCapabilities.For(null).Should().BeEmpty();

    private static IReadOnlyDictionary<string, Application.Ucp.Models.Profile.CapabilityDeclaration> Negotiate(
        IReadOnlyDictionary<string, IReadOnlySet<string>> platform) =>
        CapabilityNegotiator.Intersect(BusinessCapabilities.For(CompleteManifest), platform);

    private static Dictionary<string, IReadOnlySet<string>> Platform(params string[] capabilities) =>
        capabilities.ToDictionary(c => c, IReadOnlySet<string> (_) => new HashSet<string> { UcpProtocol.Version });
}
