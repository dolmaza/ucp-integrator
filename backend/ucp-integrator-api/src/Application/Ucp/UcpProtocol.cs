namespace UcpIntegrator.Application.Ucp;

/// <summary>The UCP release this gateway implements and the names it advertises (PLAN §1: pinned to one version).</summary>
public static class UcpProtocol
{
    public const string Version = "2026-08-25";

    public const string ShoppingService = "dev.ucp.shopping";

    /// <summary>
    /// The vendor namespace for this gateway's own extensions. A working choice until the first public release
    /// (PLAN §8): renaming it breaks agents that negotiated it, so it lives only here.
    /// </summary>
    public const string VendorNamespace = "com.ucpintegration";

    public const string VendorAuthority = "ucpintegration.com";

    public static class Capabilities
    {
        public const string Checkout = "dev.ucp.shopping.checkout";
        public const string Cart = "dev.ucp.shopping.cart";
        public const string CatalogSearch = "dev.ucp.shopping.catalog.search";
        public const string CatalogLookup = "dev.ucp.shopping.catalog.lookup";
        public const string Fulfillment = "dev.ucp.shopping.fulfillment";
        public const string Discount = "dev.ucp.shopping.discount";
        public const string Order = "dev.ucp.shopping.order";
        public const string BuyerIdentity = VendorNamespace + ".shopping.buyer_identity";
        public const string AddressDetails = VendorNamespace + ".shopping.address_details";

        /// <summary>AP2 mandates (payment/extensions/ap2-mandates): signed checkouts and buyer-signed checkout mandates.</summary>
        public const string Ap2Mandate = "dev.ucp.common.payment.ap2_mandate";

        /// <summary>Identity linking (common/identity-linking): OAuth 2.0 account linking, ADR-0008.</summary>
        public const string IdentityLinking = "dev.ucp.common.identity_linking";
    }

    public static string SpecUrl(string path) => $"https://ucp.dev/{Version}/specification/{path}";

    public static string SchemaUrl(string path) => $"https://ucp.dev/{Version}/{path}";

    public static string VendorSchemaUrl(string path) => $"https://{VendorAuthority}/ucp/{Version}/schemas/{path}";
}
