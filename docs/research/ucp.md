# UCP in the gateway

The gateway speaks the Universal Commerce Protocol, release **2026-08-25**, over REST and MCP. This note covers what is implemented as of Phase 11 (catalog, carts, checkout, payments and AP2, orders, identity linking, the MCP binding), where the contract lives, and the decisions that are not obvious from the spec.

## Contract

| What | Where |
| --- | --- |
| Official schemas and service descriptions, unmodified | `backend/ucp-integrator-api/contracts/ucp/2026-08-25/` (tag `v2026-08-25`) |
| Vendor extensions | `backend/ucp-integrator-api/contracts/ucpintegration/2026-08-25/schemas/shopping/` |
| Wire models | `src/Application/Ucp/Models` (hand-written, see ADR-0011) |
| Schema checks | `tests/Api.EndToEndTests/Ucp/UcpSchemas.cs` |
| Conformance run | `backend/ucp-integrator-api/conformance/` |

The vendor extension schemas must be published at `https://ucpintegration.com/ucp/2026-08-25/schemas/shopping/{buyer_identity,address_details}.json`. Agents resolve them from those addresses, and the authority binding (below) only accepts schemas served from the namespace's own host.

## Endpoints

| Route | Capability |
| --- | --- |
| `GET /.well-known/ucp` | Business profile. `Cache-Control: public, max-age=300` and an `ETag`; answers `304` to `If-None-Match`. |
| `POST /ucp/v1/catalog/search` | `dev.ucp.shopping.catalog.search` |
| `POST /ucp/v1/catalog/lookup`, `POST /ucp/v1/catalog/product` | `dev.ucp.shopping.catalog.lookup` |
| `POST/GET/PUT /ucp/v1/carts[/{id}]`, `POST …/{id}/cancel` | `dev.ucp.shopping.cart` |
| `POST/GET/PUT /ucp/v1/checkout-sessions[/{id}]`, `POST …/{id}/cancel` | `dev.ucp.shopping.checkout`, with `fulfillment`, `discount` and the two vendor extensions |
| `POST /ucp/mcp` | The same operations as MCP tools (see MCP below) |

Capabilities are advertised only while a published connector covers every required operation (`BusinessCapabilities.For`). Without one, the profile lists no capabilities and every shopping route answers `503 service_unavailable` with `Retry-After`.

## Negotiation

Every shopping request carries `UCP-Agent: profile="https://…"`. It is an RFC 8941 dictionary, and the profile must be an sf-string: a token or number is refused.

1. The profile URL must be absolute https. Development and the conformance stack allow http and private addresses (`Ucp:AllowInsecureProfileUrls`).
2. The profile is fetched without following redirects, capped at 256 KB and 5 s, and cached for its `max-age` (default 5 minutes, at most 24 hours).
3. Authority binding: a capability named `com.example.x` counts only if it declares a schema (the platform schema requires one) served over https from `example.com` or a subdomain of it.
4. The session gets the intersection of the business's and the agent's capabilities, at exactly the same version. Extensions whose parent capability did not survive are pruned.
5. An agent that shares nothing with the route gets `200` with `ucp.status: "error"` and `capabilities_incompatible`.

## Errors

Protocol failures are an HTTP status with `{ "code", "content" }`:

| Code | Status |
| --- | --- |
| `invalid_profile_url`, `invalid_request`, `request_too_large` | 400 |
| `not_found` (route-level) | 404 |
| `idempotency_conflict`, `request_in_progress` | 409 |
| `profile_malformed`, `version_unsupported` | 422 |
| `profile_unreachable` | 424 |
| `service_unavailable` (with `Retry-After`) | 503 |

Business outcomes are `200` with `ucp.status: "error"` and `messages[]`: an unknown checkout, cart or product, out of stock, a refused discount code (a `warning`, with the valid codes still applied), an address nobody delivers to. That includes a missing checkout or cart, which the cart spec defines as a business outcome.

## Idempotency and request ids

- `Request-Id` is echoed on every response.
- `Idempotency-Key` is required on every state-changing route (create, update, complete and cancel of carts and checkouts), as `rest.openapi.json` marks it; a request without one is `invalid_request` (400). It is UCP's replay protection, which is why a signature need not carry `created` (ADR-0012). The key is scoped to the agent profile, method and path. The first request claims it in Redis (`SET NX`) under a random owner token, as a 60-second lease that it renews every 20 seconds while it runs. Only the owner can store the response or release the key, so a request that lost its lease can't overwrite or free another's claim. The response is stored for 48 hours, and a repeat with the same body replays it. A different body gets `idempotency_conflict`, and a repeat while the first is still running gets `request_in_progress`. A `5xx` releases the key so the agent can retry. If Redis is unreachable, keyed requests fail closed with `503`.

## Sessions

Following ADR-0003, the platform holds the cart. The gateway keeps a thin session row (`checkout_sessions`, `cart_sessions`) with the platform cart reference, the owning agent, the status, the chosen fulfillment method, the agent's id for the shipping destination, and a revision for optimistic concurrency. Checkouts live 6 hours and carts 1 day. An expired checkout reads back as `canceled`.

Converting a cart (`cart_id` on create) reuses the cart's platform reference, so the cart and checkout stay linked while the checkout is open (cart/index.md, Cart lifecycle after conversion). A second conversion of the same cart returns the open checkout. A unique index on `open_cart_id` guarantees at most one open checkout per cart: if two conversions race, the loser gets a conflict, and its retry returns the winner's checkout. Payload fields that the cart already settles are ignored, following the cart spec.

## Fulfillment

If the published connector maps `fulfillment.getOptions`, the platform quotes shipping. Otherwise the gateway quotes from the store's fallback rules (Fulfillment in the console). Delivery options are offered once the address falls in one of their areas, and pickup options are offered from the start. Each option is free from its threshold upwards.

## Buyer fields

Store settings say what a checkout needs: contact (email, phone, either, or both), name, personal ID, district and landmark. A missing field is a `recoverable` message when the agent negotiated the extension that carries it. Without that extension it is `requires_buyer_input`, the checkout becomes `requires_escalation`, and its `continue_url` is the storefront address.

## Catalog search filters

The canonical search takes at most one category and no price, so the gateway enforces the UCP filters itself:
- **Categories:** one category is pushed down to the connector. With several, the connector is asked for none and the gateway keeps products in any of them (OR).
- **Price:** bounds are applied when `context.currency` is absent or matches the store's currency. A product matches if its own price or any variant's price is in range. With any other currency the bounds are ignored, and an info message `filter_ignored` says so.
- **Short pages:** filtering can return a short page while the cursor continues; `limit` is a requested size.

## Catalog cache

Search and lookup results are cached in Redis for 60 seconds. The key is built from the active connector version and a hash of the input, so publishing a version invalidates the cache without a flush. When Redis is down, every read is a miss, and `/health` reports Degraded.

## Agent authentication

Every UCP request passes the agent gate after negotiation (ADR-0012). It checks:
- the Content-Digest;
- an RFC 9421 signature, with keys from the `UCP-Agent` profile's `keys[]` (Web Bot Auth included);
- or an `X-API-Key` bound to that same agent.

Then it applies the security policy and the agent registry (pending agents get `profile_not_trusted`), and spends one token of the agent's rate limit. A signature must cover the target, `content-digest` and `content-type` when there is a body, and `ucp-agent` and `idempotency-key` when they are sent.

Every response carries `Content-Digest` and an RFC 9421 signature (`@status`, `content-digest`, `content-type`). The signing key is published in `/.well-known/ucp` `keys[]`, and retired keys stay there for 7 days.

## Complete Checkout and payments

`POST /checkout-sessions/{id}/complete` re-validates, places a pending order, pays, and maps the result (ADR-0013):
- `completed` with `order`;
- `requires_escalation` with `continue_url` to the platform's payment page;
- `payment_failed` on `$.payment`, with the order kept.

After an order the session is rendered from a sealed snapshot. Repeating `/complete` on a completed checkout answers the same order.

`payment_handlers` lists each path that is switched on and that the connector supports: hosted page, cash on delivery, the configured wallet (for example `com.google.pay`), and saved card.

With `dev.ucp.common.payment.ap2_mandate` negotiated:
- Every checkout carries `ap2.merchant_authorization`, a detached ES256 JWS over the JCS checkout without `ap2`.
- `/complete` requires a verified SD-JWT checkout mandate whose `checkout_jwt` matches the current terms; otherwise it answers `mandate_required` or `mandate_scope_mismatch`.

## Orders and order webhooks

`dev.ucp.shopping.order` is advertised (ADR-0014).
- `GET /orders/{id}` returns the full order entity: lines from the checkout snapshot, the expectation for the chosen delivery, `shipped` and `delivered` events with tracking, and `cancellation` and `refund` adjustments. It reads the platform first, so it is current without a Worker. Only the agent that placed the order can read it; any other agent gets `not_found`.
- Every change is pushed to the agent's `config.webhook_url` as the full order entity. Each delivery is signed with RFC 9421 over the event identity, carries `Webhook-Id` and `Webhook-Timestamp` that stay the same across retries, is retried with backoff for about a day, and is then dead-lettered for replay from the console.
- Changes reach the gateway through HMAC-signed platform webhooks, with polling as the fallback.
- `PUT /orders/{id}` and `/testing/simulate-shipping` are not offered: they answer 405 and 404.

## Identity linking

`dev.ucp.common.identity_linking` is advertised once linking is active (ADR-0015), with `config.scopes` empty so nothing requires a linked buyer. The gateway is the OAuth 2.0 authorization server: RFC 8414 metadata at `/.well-known/oauth-authorization-server` (S256 PKCE, `iss` in responses), RFC 9728 at `/.well-known/oauth-protected-resource`, opaque rotating tokens, RFC 7009 revocation. The shopper signs in on hosted pages with an SMS code. A bearer token the gateway will not honour gets 401, `WWW-Authenticate: Bearer ... resource_metadata=...` and an `identity_required` message. A linked buyer is prefilled and offered saved addresses as destinations `saved_<digest>` (derived from the address, so a stale choice is refused rather than mapped to another address).

## MCP

The shopping service is also bound to MCP at `POST /ucp/mcp`, declared as a second `dev.ucp.shopping` service entry (`transport: mcp`, schema `services/shopping/mcp.openrpc.json`). ADR-0016 has the details. In short:
- Stateless Streamable HTTP. Each POST carries one JSON-RPC message and gets one JSON answer. There are no sessions and no SSE stream, and batches are refused.
- `initialize`, `ping` and `tools/list` are open. `tools/list` offers the 13 tools of the published connector's capabilities: `search_catalog`, `lookup_catalog`, `get_product`, `create/get/update/cancel_cart`, `create/get/update/complete/cancel_checkout` and `get_order`.
- `tools/call` reads `arguments.meta["ucp-agent"].profile`, `meta["idempotency-key"]`, `id` and the payload (`checkout`, `cart`, `catalog`), then runs the REST pipeline. The HTTP request is signed and digested as on REST, and a linked buyer's token goes in `Authorization`.
- A result carries the UCP payload in `structuredContent` and again as text. A protocol error carries `data.code`, the REST HTTP status, `-32001` for negotiation, `-32600` for other 400s, `-32603` for 500 and `-32000` otherwise.

## Not yet

- Dynamic client registration (RFC 7591) for identity linking: clients are registered by an Admin (ADR-0015).

## Conformance

The CI job `conformance` runs the official suite (core and shopping, pinned commit) against compose. Its gate is `conformance/expected_failures.txt`, which today lists only `test_version_negotiation`: Phase 5 passes the nine `/complete` tests, and Phase 6 the order and webhook tests. That test sends the literal `profile="..."`, and the gateway rightly refuses it. See `conformance/README.md`. The suite has no MCP runner: every MCP requirement at the pinned commit is marked untestable. The MCP binding is covered by `McpTests` and the MCP cases in `AgentSecurityTests` and `IdentityLinkingTests`.
