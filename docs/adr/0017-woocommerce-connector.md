# ADR-0017: The WooCommerce connector: Store API plus companion plugin, no code adapter
Status: Accepted (Phase 9). Builds on ADR-0001, ADR-0003, ADR-0005, ADR-0009 and ADR-0014; refines ADR-0002 for WooCommerce.

## Context
PLAN Phase 9 expected the WooCommerce connector to be "declarative mappings plus a small C# adapter for order
placement and payment result interpretation". The research ([`docs/research/woocommerce/REPORT.md`](../research/woocommerce/REPORT.md))
ran every flow against a live WooCommerce 11.3 shop and found:

- the Store API covers catalog and cart, anonymously, with a cart named by a `Cart-Token` **response header**;
- its batch route turns "replace the lines" and "replace the coupons" into one call each;
- the REST API v3 needs shop-wide keys, has no cart, and bypasses checkout validation, so it is not used;
- the Store API has no pending order to pay later. That gap, payments through the shop's gateways, customers by
  phone and order signals are what the companion plugin (ADR-0009) is for anyway.

## Decision
**Every operation is one declarative call.** The plugin, not a C# adapter, absorbs the multi-step work:
- Catalog, cart, shipping rates, coupons, buyer and address go to the **Store API**.
  - The cart ref is the `Cart-Token`.
  - Batches end with a request that answers with the cart, so their last response maps like any cart.
  - WordPress answers every batch with 207, so error rules test the inner statuses.
- Orders, payment, customers and order changes go to the plugin's **`ucp-integrator/v1`**.
  - Placement runs WooCommerce's own checkout code on the token's cart.
  - Payment runs the shop's gateways and returns the canonical outcome: `paid`, `redirect`, `deferred` or `failed`.

No code-adapter mechanism is built: ADR-0002 stays the escape hatch for a platform that needs one.

**Engine change:** response headers are visible to mappings and error messages as `headers['lower-case-name']`.
That lets the template read `Cart-Token` and `X-WP-TotalPages`. It is generic: a `Location` header can be read the
same way.

**Authentication:** the connector's existing `hmac` scheme. The signed payload is
`{{ timestamp }}.{{ method }}.{{ path }}.{{ query }}.{{ body }}`, hex-encoded. Headers are `X-UCP-Signature` and
`X-UCP-Timestamp`. The plugin accepts a timestamp up to 300 s off. The same secret signs the plugin's order webhooks
(`X-UCP-Signature: sha256=<hex>`, order in `$.order_id`).

**The plugin's trust boundary.** Every route is HMAC-only, and only orders the integrator placed are visible.
- Unknown orders read as 404.
- A signed Store API request with a lost `Cart-Token` gets a 404. The Store API would otherwise start a new empty
  cart silently.
- Saved cards: a guest order is assigned to the card's owner, and the plugin acts as that user for the charge only,
  as gateways require. It trusts the integrator to have linked that buyer (ADR-0006, ADR-0008), as it already
  trusts it with customer lookups.

**Payment paths.** The template advertises only hosted page and cash on delivery, which every shop can carry. The
hosted page is WooCommerce's pay-for-order page, so it works with any gateway, including Bank of Georgia, TBC and
Flitt. Wallet tokens and saved cards depend on the shop's gateways: the operator adds them once the plugin's
`/capabilities` reports support. No Georgian gateway plugin supports either today.

**Georgian addresses.** WooCommerce has no GE locale and otherwise requires state and postcode. The plugin makes both
optional for GE by default, behind a setting.

**What UCP sends that WooCommerce would refuse or change.** The conformance run found two gaps, and the plugin closes
both:
- A UCP destination carries no recipient name, and WooCommerce requires one. At placement the plugin uses the
  buyer's billing name.
- WooCommerce lower-cases coupon codes. The coupons batch also stores the codes as the agent spelled them, through
  the cart extension, and the template reports applied coupons in that spelling.

**Tests.**
- `WooCommerceTemplateTests` replays a recorded full test run, including headers and signatures, in every CI run.
- `WooCommerceLiveTests` runs against the dev shop (`backend/ucp-integrator-woocommerce-plugin/dev`: WordPress 7.1,
  WooCommerce 11.3.1 pinned) in its own CI job.
- The plugin has its own PHPUnit job (PHP 8.1, the lowest version it supports) and zip artifact.
- The same job runs the official conformance suite through a gateway that sells from the dev shop
  (`docker-compose.woocommerce.yml`, `conformance/woocommerce/`). The result is the same as for the mock shop:
  66 passed, 23 skipped, and only the listed `test_version_negotiation` failure.

## Consequences
- A WooCommerce shop needs only the plugin and a secret. No platform-specific code ships in the gateway image.
- The plugin depends on Store API classes the block checkout uses (`SessionHandler`, `OrderController`,
  `CartTokenUtils`). These are not a documented extension API, so a WooCommerce major is verified by the live job
  before the pin moves.
- A cart update is not atomic: a refused line leaves earlier ones applied. The gateway re-reads the cart after every
  change (ADR-0003), so what it reports is still the truth.
- A cart holds at most 23 distinct lines per update, because a batch runs at most 25 requests.
- The canonical cart ref is a bearer token for the cart, valid for 48 hours. Like any platform ref, it is kept in the
  session row and in recorded test runs. It grants access to that one anonymous cart only, and it expires on its own.

## Amendment (7 December 2026): webhooks sign their timestamp and have their own secret (security review L3)

The plugin's order webhooks were signed over the body alone, with the same secret the integrator signs its requests with, and the gateway's endpoint had no rate limit. A captured webhook could be sent again for ever (it only makes the gateway read the order back), and one secret leaking exposed both directions.

- **Timestamp.** A webhook now carries `X-UCP-Timestamp` (Unix seconds, the time of the send, so a retry is fresh) and is signed over `{timestamp}.{body}`. The gateway (`PlatformWebhooks:TimestampHeader`, `MaxAge` of five minutes) refuses one that is missing, malformed or too far from its clock. The mock shop does the same with `X-Shop-Timestamp`, the gateway's default.
- **Per-direction secrets.** The plugin has a webhook secret (`ucp_integrator_webhook_secret`, or `UCP_INTEGRATOR_WEBHOOK_SECRET` in `wp-config.php`), generated on a new install and refused if it equals the shared secret. The gateway already held the two under different vault names.
- **Rate limit.** `POST /platform/webhooks/orders` is limited per client network (`PlatformWebhookPermitLimit`, 300 a minute).

Compatibility, chosen on purpose:

- A gateway with this change refuses webhooks from plugin 0.1.0, which sign no timestamp. Polling still picks the orders up, later. Update the plugin with the gateway.
- A shop set up before this keeps signing webhooks with the shared secret until its admin sets a webhook secret in the plugin and stores it in the gateway. Generating one on update would have broken its webhooks silently.
- `PlatformWebhooks:TimestampHeader` may be set empty for a platform that can only sign the body. Its webhooks can then be replayed.
