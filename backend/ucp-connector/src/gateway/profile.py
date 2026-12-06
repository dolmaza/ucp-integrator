"""Our UCP agent (platform) profile, served at /.well-known/ucp."""

UCP_VERSION = "2026-08-25"
_SPEC = f"https://ucp.dev/{UCP_VERSION}/specification"
_SCHEMAS = f"https://ucp.dev/{UCP_VERSION}/schemas/shopping"

# Copied from the merchant's profile. The two com.ucpintegration.* capabilities are left out on purpose: they carry
# the buyer's personal ID and passport numbers, and their schema URLs don't resolve.
_CAPABILITIES = {
    "dev.ucp.shopping.catalog.search": ("shopping/catalog/search", "catalog_search.json", None),
    "dev.ucp.shopping.catalog.lookup": ("shopping/catalog/lookup", "catalog_lookup.json", None),
    "dev.ucp.shopping.checkout": ("shopping/checkout", "checkout.json", None),
    "dev.ucp.shopping.fulfillment": ("shopping/extensions/fulfillment", "fulfillment.json", "dev.ucp.shopping.checkout"),
    "dev.ucp.shopping.discount": ("shopping/extensions/discount", "discount.json", "dev.ucp.shopping.checkout"),
    "dev.ucp.shopping.order": ("shopping/order", "order.json", None),
}


def build_profile(signing_jwk: dict[str, str]) -> dict:
    capabilities = {}
    for name, (spec, schema, extends) in _CAPABILITIES.items():
        declaration = {"version": UCP_VERSION, "spec": f"{_SPEC}/{spec}", "schema": f"{_SCHEMAS}/{schema}"}
        if extends:
            declaration["extends"] = extends
        capabilities[name] = [declaration]
    return {
        "ucp": {
            "version": UCP_VERSION,
            "services": {
                "dev.ucp.shopping": [
                    {
                        "version": UCP_VERSION,
                        "spec": f"{_SPEC}/overview",
                        "transport": "rest",
                        "schema": f"https://ucp.dev/{UCP_VERSION}/services/shopping/rest.openapi.json",
                    }
                ]
            },
            "capabilities": capabilities,
            "payment_handlers": {},
        },
        "keys": [signing_jwk],
    }
