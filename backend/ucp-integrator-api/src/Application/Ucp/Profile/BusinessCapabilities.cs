using System.Text.Json.Nodes;
using UcpIntegrator.Application.Ucp.Models.Profile;
using UcpIntegrator.Domain.Connectors.Manifest;
using C = UcpIntegrator.Application.Ucp.UcpProtocol.Capabilities;

namespace UcpIntegrator.Application.Ucp.Profile;

/// <summary>
/// The capabilities this gateway advertises, derived from the live connector's manifest: nothing is offered that
/// the connector cannot carry (PLAN §3.1). With no complete published connector there is nothing to offer.
/// </summary>
public static class BusinessCapabilities
{
    /// <param name="identityLinking">Identity linking is live (<see cref="Linking.LinkingStatus.Active"/>).</param>
    public static IReadOnlyDictionary<string, CapabilityDeclaration> For(ConnectorManifest? manifest, bool identityLinking = false)
    {
        if (manifest is not { MissingRequiredOperations.Count: 0 })
        {
            return new Dictionary<string, CapabilityDeclaration>();
        }

        var capabilities = new Dictionary<string, CapabilityDeclaration>(StringComparer.Ordinal)
        {
            [C.Checkout] = Official("shopping/checkout", "schemas/shopping/checkout.json"),
            [C.Cart] = Official("shopping/cart", "schemas/shopping/cart.json"),
            [C.CatalogSearch] = Official("shopping/catalog/search", "schemas/shopping/catalog_search.json"),
            [C.CatalogLookup] = Official("shopping/catalog/lookup", "schemas/shopping/catalog_lookup.json"),
            [C.Order] = Official("shopping/order", "schemas/shopping/order.json"),
            [C.Fulfillment] = Official("shopping/extensions/fulfillment", "schemas/shopping/fulfillment.json", C.Checkout),
            [C.Discount] = Official("shopping/extensions/discount", "schemas/shopping/discount.json", C.Checkout, C.Cart),
            [C.BuyerIdentity] = Vendor("shopping/buyer_identity.json", C.Checkout),
            [C.AddressDetails] = Vendor("shopping/address_details.json", C.Checkout),
            // Mandates are presented as SD-JWT (payment_ap2_mandate.json; AP2 v0.2, dc+sd-jwt).
            [C.Ap2Mandate] = Official("payment/extensions/ap2-mandates", "schemas/common/payment_ap2_mandate.json", C.Checkout) with
            {
                Config = new JsonObject { ["vp_formats_supported"] = new JsonObject { ["dc+sd-jwt"] = new JsonObject() } },
            },
        };

        if (identityLinking)
        {
            // No scope gates an operation: guest checkout always works (ADR-0008). Linking only adds what the
            // authorization server's scopes_supported names; agents discover it through RFC 8414 on this origin.
            capabilities[C.IdentityLinking] = Official("common/identity-linking", "schemas/common/identity_linking.json") with
            {
                Config = new JsonObject { ["scopes"] = new JsonObject() },
            };
        }

        return capabilities;
    }

    private static CapabilityDeclaration Official(string spec, string schema, params string[] extends) =>
        new(UcpProtocol.Version, UcpProtocol.SpecUrl(spec), UcpProtocol.SchemaUrl(schema), extends);

    private static CapabilityDeclaration Vendor(string schema, params string[] extends)
    {
        var url = UcpProtocol.VendorSchemaUrl(schema);
        return new(UcpProtocol.Version, url, url, extends);
    }
}
