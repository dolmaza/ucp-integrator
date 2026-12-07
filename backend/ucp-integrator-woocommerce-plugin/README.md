# UCP Integrator Connector (WooCommerce plugin)

The PHP companion plugin of the UCP Integrator (ADR-0009, ADR-0017). It adds what WooCommerce's Store API lacks for
agent commerce: pending orders from Store API carts, payment through the shop's own gateways, customers by phone,
order changes (signed webhooks and a polling feed), and a few Store API fields. Research behind it:
[`docs/research/woocommerce/REPORT.md`](../../docs/research/woocommerce/REPORT.md).

```
plugin/          the plugin as installed (no build step, no Composer at runtime)
  src/           PSR-4 classes: RestApi, Orders, Payments, Customers, StoreApiExtension, Webhooks, Settings, …
tests/Unit/      PHPUnit tests of the pure classes (signatures, phones, money, payment outcomes, cursors)
dev/             a disposable WordPress + WooCommerce shop with the plugin mounted, and a test gateway
bin/build-zip.sh the installable zip
```

## The API (`/wp-json/ucp-integrator/v1`)

Every route requires `X-UCP-Timestamp` (Unix seconds, ±300 s) and `X-UCP-Signature`: lower-case hex
HMAC-SHA256 of `{timestamp}.{METHOD}.{path}.{query}.{body}` under the shared secret. That is the integrator
connector's `hmac` auth with payload template `{{ timestamp }}.{{ method }}.{{ path }}.{{ query }}.{{ body }}`.

| Route | Does |
|---|---|
| `GET /capabilities` | enabled gateways and which payment paths the shop can carry |
| `POST /orders` (header `Cart-Token`) | pending order from the Store API cart; stock held; a retry with the same cart returns the same order |
| `GET /orders/{id}` · `POST /orders/{id}/cancel` | read, cancel (unpaid only; releases stock) |
| `GET /orders?customer=&page=&per_page=` | a customer's orders |
| `GET /orders/changes?since=&limit=` | orders placed through the integrator, changed after the cursor (`{seconds}:{order id}`, opaque to the integrator), oldest first |
| `POST /orders/{id}/pay` `{type, token?, provider?, return_url?}` | `hostedPage` → pay-for-order URL · `cashOnDelivery` · `walletToken` (filter `ucp_integrator_pay_with_wallet_token`) |
| `POST /orders/{id}/pay-with-token` `{token_id}` | charges a WooCommerce saved card through its gateway |
| `GET /customers?phone=+995…` (billing phone only) · `/customers/{id}/addresses` · `/customers/{id}/payment-tokens` | identity linking |

Errors are WordPress REST errors: `{"code": "...", "message": "...", "data": {"status": 4xx}}`. Payment answers
`{"status": "paid|redirect|deferred|failed", "redirect_url", "transaction_id", "message", "order"}`.

Order webhooks: `POST` to the configured URL (trusted as configured, even on a private network or an unusual port; redirects are not followed) with `{"event_id","order_id","status","occurred_at"}` and
`X-UCP-Timestamp` (Unix seconds, the time of this send) and `X-UCP-Signature: sha256=<hex HMAC of "{timestamp}.{body}">`;
configure the integrator with `PlatformWebhooks__SignatureHeader=X-UCP-Signature`,
`PlatformWebhooks__TimestampHeader=X-UCP-Timestamp`, `PlatformWebhooks__SignaturePrefix=sha256=`. The integrator
refuses a webhook whose timestamp is more than five minutes off.

Webhooks are signed with the **webhook secret**, not the shared secret the integrator signs its requests with, so
neither direction's secret is of use in the other. A new install generates both. A shop set up before the webhook
secret existed keeps signing with the shared secret until one is set under WooCommerce → UCP Integrator (or
`UCP_INTEGRATOR_WEBHOOK_SECRET` in `wp-config.php`) and stored in the integrator as `platform-webhook-secret`.

## Develop

```sh
# unit tests and lint (PHP 8.1+ with Composer; dev tools are resolved for PHP 8.1)
composer install && composer test && composer lint

# a shop at http://localhost:8095 (admin/admin) with the plugin, a test gateway and sample products
cd dev && docker compose up -d --wait && MSYS_NO_PATHCONV=1 docker compose run --rm cli sh /setup.sh

# the integrator's tests against it (from backend/ucp-integrator-api)
UCP_WOO_URL=http://localhost:8095 dotnet test --filter Category=WooCommerceLive

# the zip
sh bin/build-zip.sh
```

The official UCP conformance suite can run against this shop too: see
[`conformance/README.md`](../ucp-integrator-api/conformance/README.md#against-woocommerce).

`dev/mu-plugins/ucp-test-gateway.php` is a development-only gateway: it supports saved cards and wallet tokens and
declines tokens and cards ending in `0002`. It is mounted by the dev stack only and never shipped.
