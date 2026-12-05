# WooCommerce — connector research report

- **Date:** 2026-12-06   **Target:** WooCommerce 11.3.1 on WordPress 7.1 (PHP 8.3), Store API v1, plus the
  Georgian payment plugins of Bank of Georgia, TBC Bank and Flitt   **Status:** verified for WooCommerce, the
  Store API and the companion plugin (against a live shop); partial for the Georgian payment plugins (public sources only)
- **Data of interest:** products and variations, server-side carts, orders, payments, customers, order status changes

Everything marked *verified* was reproduced against the dev shop in
`backend/ucp-integrator-woocommerce-plugin/dev` (`docker compose up -d --wait`, then `setup.sh`), with the probe in
[`probes/woo_probe.py`](probes/woo_probe.py). Captured responses are in [`samples/`](samples/); all data in them is
the dev shop's fake catalog and customer.

## 1. Website overview

WooCommerce is a WordPress plugin. A shop exposes three HTTP surfaces under `/wp-json/` (pretty permalinks; with
"Plain" permalinks the same routes are reachable only as `/?rest_route=/...`):

| Surface | Auth | Use for the integrator |
|---|---|---|
| **Store API** `wc/store/v1` | none (public), carts by `Cart-Token` | catalog, cart, shipping rates, coupons — what a storefront does |
| **REST API v3** `wc/v3` | consumer key/secret (Basic over HTTPS, OAuth 1.0a over HTTP) | admin CRUD; not used (see §6) |
| **Companion plugin** `ucp-integrator/v1` | HMAC (shared secret) | orders, payments, customers, order changes (ADR-0009) |

Rendering mode is irrelevant here: every surface is JSON. No anti-bot layer in WooCommerce itself; shops behind
Cloudflare or a WAF may challenge non-browser clients (see §8).

## 2. Search flow

```
GET /wp-json/wc/store/v1/products?search=honey&category=&page=1&per_page=20
```
- *Verified.* Anonymous. Full-text over title, content and SKU (WordPress search semantics: words, not prefixes).
  `category` takes category ids or slugs, comma-separated. `include=11,13` fetches by id (the lookup call).
  `type=variation&include=15` returns variations, which the plain listing never does.
- Pagination: `page` / `per_page` (max 100). The total is only in response headers: `X-WP-Total`,
  `X-WP-TotalPages`. The connector reads `X-WP-TotalPages` to decide the next cursor (the engine exposes response
  headers to mappings; see ADR-0017).
- Sorting: `orderby` (`date`, `price`, `popularity`, `rating`, `title`, `menu_order`) and `order`. Default is newest
  first.
- Sample: [`samples/store-products.json`](samples/store-products.json) (one simple, one variable product, with the
  plugin's extension).

## 3. Data retrieval strategy

| Data | In search response? | Details call needed? | Extra calls? | JS needed? | Auth needed? |
|---|---|---|---|---|---|
| Product title, description, price, stock flag, images, categories, SKU | yes | no | no | no | no |
| Variation ids and attributes | yes | — | — | no | no |
| Variation prices, stock, SKU | **no** (Store API) | `type=variation&include=` | one per page | no | no |
| — with the companion plugin | yes, `extensions["ucp-integrator"].variations` | no | no | no | no |
| Cart, totals, shipping rates, coupons | cart responses | no | no | no | Cart-Token |
| Cart line's parent product of a variation | **no** (Store API) | — | — | — | — |
| — with the companion plugin | yes, `items[].extensions["ucp-integrator"].product_id` | | | | |
| Orders, payment, customers | — | plugin routes | — | no | HMAC |

## 4. Entity schema

### Product (Store API `GET /products`)

| Field | Type | Source | Example | Notes |
|---|---|---|---|---|
| `id` | int | search | `11` | Stable id; lookup by `include=`. Canonical id is its string. |
| `name` | string (HTML entities) | search | `Georgian Honey 500g` | The plugin adds `extensions["ucp-integrator"].title` as plain text. |
| `type` | `simple` · `variable` · `grouped` · `external` | search | `variable` | Grouped/external products cannot be added to a cart by id. |
| `sku` | string | search | `HONEY-500` | Optional, may be `""`. |
| `prices.price` | string, **minor units** | search | `"2450"` | Also `regular_price`, `sale_price`, `currency_code`, `currency_minor_unit` (2 for GEL). Already tax-adjusted per the shop's display setting. For a variable product it is the lowest variation price, with `price_range`. |
| `on_sale` | bool | search | `false` | |
| `is_purchasable`, `is_in_stock` | bool | search | `true` | Stock quantity is not exposed (only `low_stock_remaining` when low). |
| `short_description`, `description` | HTML | search | `<p>Honey</p>` | The plugin adds plain `extensions["ucp-integrator"].description`. |
| `images[]` | `{id, src, thumbnail, srcset, alt, name}` | search | | `src` is the full image. |
| `categories[]` | `{id, name, slug, link}` | search | | |
| `permalink` | URL | search | | |
| `variations[]` | `{id, attributes:[{name,value}]}` | search | `[{"id":14,...}]` | No price or stock. |
| `extensions["ucp-integrator"].variations[]` | `{id, title, sku, price:{amount_minor,currency}, regular_price, in_stock, stock_quantity}` | plugin | | Published variations only. |

Variants are separate WooCommerce products (`product_variation`) with their own id, SKU, price and stock; a cart line
names the variation id. The **stable identifier** is the numeric post id (SKUs are optional and editable).

### Cart (Store API)

[`samples/store-cart.json`](samples/store-cart.json). Money fields are strings in minor units.

| Field | Notes |
|---|---|
| `items[].key` | Line id (hash). `id` is the product or variation id; `type` says which; `variation[]` lists attributes. |
| `items[].prices.price`, `items[].totals.line_subtotal` / `line_total` | Unit price; line before / after coupons. |
| `coupons[]` | `{code, label, discount_type, totals.total_discount}`. Codes come back lower-cased; the plugin's `extensions["ucp-integrator"].coupon_codes` keeps the agent's spelling. |
| `totals` | `total_items`, `total_discount`, `total_shipping` (`null` before rates are calculated), `total_tax`, `total_price`, `currency_code`. |
| `shipping_rates[].shipping_rates[]` | Per package: `rate_id` (`flat_rate:1`), `name`, `price`, `method_id` (`flat_rate`, `local_pickup`, `free_shipping`, `pickup_location`), `delivery_time`, `selected`. |
| `billing_address`, `shipping_address` | WooCommerce fields (`first_name`, `last_name`, `address_1`, `address_2`, `city`, `state`, `postcode`, `country`, `phone`; billing also `email`). |
| `extensions["ucp-integrator"]` | Plugin: `personal_id`, `passport_no`, `district`, `landmark`. |

### Order (plugin `OrderView`)

[`samples/plugin-order.json`](samples/plugin-order.json): `id`, `number`, `status` (WooCommerce's, without `wc-`),
`paid` (true only when a payment date is recorded — cash on delivery is `processing` but unpaid), `payment_method`,
`transaction_id`, `total {amount_minor, currency}`, `customer_id`, `created_at`, `modified_at`, `url` (the
order-received page, carrying the order key), `payment_url` (while payable), `shipment` (from WooCommerce Shipment
Tracking's `_wc_shipment_tracking_items` meta, when present).

WooCommerce statuses and their canonical mapping (in the template): `pending`/`checkout-draft` → pending,
`on-hold` → onHold, `processing` → paid when `paid`, else processing, `completed` → completed, `cancelled`,
`refunded`, `failed`; `shipped` (added by many shipping plugins) → shipped; any other custom status → processing.

## 5. Network analysis

### Store API cart session (verified)

- `GET /cart` with no token answers with a **new** cart and a `Cart-Token` response header: a JWT (HS256, `iss:
  store-api`, `user_id: t_<hash>`, `exp` = 48 h). Every later request sends `Cart-Token: <jwt>`; the server answers
  with the same token.
- With a `Cart-Token`, write routes need no `Nonce` header (the nonce check is only for cookie sessions).
- **An invalid or expired token is not an error**: the Store API silently starts a new empty cart (`200`). The
  plugin turns that into `404 cart_not_found` for requests that carry `X-UCP-Signature`, so an agent's cart is never
  silently replaced; storefront requests are untouched.
- `POST /batch` `{requests:[{method, path, body}]}` runs up to **25** requests in one call, sharing the outer
  `Cart-Token`. It always answers **207**; each inner response has its own `status` and `body`. The connector uses
  it to replace lines (`DELETE /cart/items`, then `add-item` per line), coupons (`DELETE /cart/coupons`, then
  `POST /cart/coupons`), and buyer/address plus the plugin's extension data; a trailing `update-customer {}` makes
  the last response the cart. Inner requests are not atomic: earlier ones stay applied when a later one fails.
- `POST /cart/update-customer` **merges**: fields left out keep their values (verified). Email and phone formats are
  not validated here; order placement validates them.
- `POST /cart/select-shipping-rate {package_id, rate_id}`; `POST /cart/extensions {namespace, data}` (plugin data).

| Error code (inner or outer) | Meaning | Canonical |
|---|---|---|
| `woocommerce_rest_product_out_of_stock`, `woocommerce_rest_product_partially_out_of_stock` | quantity above stock | outOfStock |
| `woocommerce_rest_missing_attributes` | variable parent added without a variation | invalidInput |
| `woocommerce_rest_cart_invalid_product` | unknown product id | invalidInput |
| `rest_invalid_param` on `/cart/coupons` | unknown coupon code | discountInvalid (in the coupons batch) |
| `woocommerce_rest_cart_coupon_error` | coupon not applicable | discountInvalid |

### Companion plugin (verified)

Every route needs `X-UCP-Timestamp` and `X-UCP-Signature` = hex HMAC-SHA256 of
`{timestamp}.{METHOD}.{path}.{query}.{body}`, the timestamp within ±300 s. The path is the raw URL path
(`/wp-json/ucp-integrator/v1/...`) and the query the raw query string, exactly as the integrator's `hmac` auth renders
them. Unsigned or wrong: `401 unauthorized`. No secret configured: `503 not_configured`. Routes and bodies are in
the plugin's [README](../../../backend/ucp-integrator-woocommerce-plugin/README.md).

- **Order placement** (`POST /orders` with `Cart-Token`): the plugin selects the Store API's own session handler for
  that request, loads the cart, and creates the order with the Store API's `OrderController` (the same code as the
  block checkout: addresses, coupons, shipping, fees), validates it as checkout would, sets it `pending`, and holds
  its stock with `wc_reserve_stock_for_order` (held for `woocommerce_hold_stock_minutes`, 60 by default). A second
  call with an unchanged cart returns the same order.
- WooCommerce requires a **recipient name** on the shipping address. UCP destinations have none, so the plugin
  uses the billing name when the shipping name is empty (found by the conformance run).
- WooCommerce has **no address locale for Georgia**: it falls back to requiring state and postcode, so placement
  fails with `invalid_address` for typical Georgian addresses (verified). The plugin's setting (on by default) makes
  both optional for GE.
- Order webhooks: `POST {"event_id","order_id","status","occurred_at"}` with `X-UCP-Signature: sha256=<hex>`, sent
  after the response, retried by Action Scheduler (1, 4, 9, 16 min). Only orders placed through the plugin.

### Rate limits, caching, anti-bot

WooCommerce has no rate limiting by default (the Store API has an opt-in limiter, `woocommerce_store_api_rate_limit_options`,
off by default; when on it answers 429 with `RateLimit-*` headers). Store API responses send
`Cache-Control: no-store` for carts; product listings are cacheable by page caches, which many hosts apply to
`/wp-json/wc/store/v1/products` — stale prices are re-checked at the cart.

## 6. Recommended extraction strategy

**Official APIs.** The Store API for everything a shopper does (catalog, cart, shipping, coupons) and the companion
plugin for what needs privileges (orders, payment, customers, order changes).

The REST API v3 was rejected: it needs consumer keys with read/write access to the whole shop, it has no cart, and
creating orders through it skips the checkout's validation, coupons usage limits and stock holding. Pure Store API
was rejected for orders: its checkout places *and* pays in one call, offers no pending order to pay later, and its
draft orders (`GET /checkout`) were not created for a token-based session in this version (`order_id: 0`, verified).

No C# code adapter is needed: every operation is one declarative HTTP call (ADR-0017).

## 7. Implementation guidance

The connector template `woocommerce` (`Infrastructure/Connectors/Templates/woocommerce.json`) implements all of this;
it maps all 20 operations. Workflows:

1. **Search**: `GET /wc/store/v1/products` with `search`, `category`, `page` (cursor), `per_page`. Next cursor =
   page + 1 while page < `X-WP-TotalPages`. **Lookup**: `include=<ids>&per_page=100`.
2. **Cart**: create = `GET /cart` (ref = `Cart-Token` header). Lines, coupons, buyer and address are batches whose
   last response is the cart; `select-shipping-rate` for fulfilment; shipping options = the cart's `shipping_rates`.
   The canonical cart ref is the token: store it, never log it.
3. **Order**: `POST /ucp-integrator/v1/orders` with the cart's token. **Payment**: `POST /orders/{id}/pay` or
   `/pay-with-token`; outcomes `paid`, `redirect` (hosted page), `deferred` (cash on delivery, bank transfer),
   `failed` with the gateway's notice.
4. **Normalization**: Store API money is already in minor units (strings); the plugin's money is
   `{amount_minor, currency}`. Ids are strings in the canonical model (Store API ids are numbers: the template quotes
   them). Text from the Store API carries HTML entities; the plugin adds plain-text titles.
5. **Errors and retries**: 401/403 → unauthorized (wrong secret or clock skew), 404 → notFound (lost cart, unknown
   order), 409 → conflict (`not_cancellable`, `order_not_payable`, `customer_ambiguous`) or outOfStock, 4xx →
   invalidInput, 5xx → unavailable. Retry only unavailable/transport failures, with backoff; order placement is safe to
   retry (same order for the same cart); `pay` on a settled order repeats the first outcome.
6. **Clock**: the shop's clock must be within 5 minutes of the gateway's (NTP).

### Georgian payment plugins (public sources; not run)

| Plugin | Model | External token? | Saved cards? |
|---|---|---|---|
| Bank of Georgia iPay (`bog-ipay-payment-gateway`) | redirect to iPay hosted page | no | not documented; plugin last updated 2020 (v0.0.2), untested with recent WordPress |
| TBC E-commerce for WooCommerce (`tpay-ge-woocommerce`, "TBC Checkout") | redirect to TBC Checkout; background status checks | no | TBC's API supports recurring charges (`recId`, enabled per merchant by the bank), the plugin does not document it |
| Flitt (`flitt-payment-gateway-for-woocommerce`) | payment form on checkout | no | not documented |
| QuickPay.ge (aggregator for BOG, TBC and others) | hosted pages | no | not documented |

All of them implement WooCommerce's standard `process_payment` with a redirect, so they work on the **pay-for-order
page**: the hosted-page path (a) works with every one of them, and the plugin sends the shopper back to the
integrator through `woocommerce_get_return_url`. Wallet tokens (b) and saved cards (d) stay off for these shops
until a plugin supports them (the plugin's `/capabilities` reports it); cash on delivery (c) is WooCommerce core.

## 8. Risks & volatility

- **Store API internals**: the plugin uses `StoreApi\SessionHandler`, `StoreApi\Utilities\OrderController` and
  `CartTokenUtils`. They are public classes the block checkout depends on, but not a documented extension API; a
  WooCommerce major can change them. Detection: the live test job pins WooCommerce and should be run against each new
  major before bumping.
- **Batch semantics**: 25-request cap (so at most 23 distinct cart lines per update), non-atomic.
- **Gateways and saved cards**: charging a saved card relies on the `wc-{gateway}-payment-token` convention and on
  acting as the card's owner during the charge. Gateways that charge saved cards differently, or require 3-D Secure
  for merchant-initiated payments, will answer with a redirect or a failure; the outcome is reported faithfully.
- **Address rules**: shops with checkout-field plugins may require extra fields; placement then fails with
  `invalid_address` and the message names the fields.
- **Page caches and WAFs** in front of `/wp-json/` can cache Store API product pages or block the gateway's IP; the
  onboarding guide must ask for `/wp-json/wc/store/` and `/wp-json/ucp-integrator/` to be excluded from caching and
  the gateway allow-listed.
- **Licensing**: WooCommerce is GPL; the plugin is GPL-2.0-or-later as WordPress requires.

## 9. Open questions & hypotheses

- *Hypothesis*: TBC's plugin could support saved cards if TBC enables recurring payments for the merchant — needs
  the plugin source and a TBC test merchant.
- *Hypothesis*: Bank of Georgia's newer "BOG Payments" API (not the 2020 iPay plugin) may offer a maintained
  WooCommerce plugin — needs a merchant contact.
- Whether any Georgian gateway accepts a Google Pay token server-side — needs the providers' API documentation; until
  then path (b) needs a custom plugin answering `ucp_integrator_pay_with_wallet_token`.
- Multi-currency plugins (WPML/WooCommerce Multilingual, Aelia) change Store API prices per request; untested.
- Multi-package carts (several shipping packages): the template selects package 0 only.
