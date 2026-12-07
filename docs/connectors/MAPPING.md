# Mapping a store platform

The connector translates the gateway's canonical operations (`catalog.search`, `cart.create`, …) into
your store platform's own HTTP API. A connector is **declarative**: a JSON definition of requests,
response mappings and error rules, run by the engine. You edit it in the admin UI under **Connector**,
or through the admin API (`/admin/connector`).

## Lifecycle

```
draft ──full test passes──▶ tested ──publish──▶ published (live)
  ▲                                                  │
  └──────────── start a draft from any version ◀─────┘
```

- There is one connector per installation. Each version has a definition and a status.
- Only a draft (tested or not) can change. Saving needs the revision you loaded; if someone else
  saved in between, the API answers `409 Connector.StaleRevision`.
- A **full test** runs every mapped operation against the real platform, in contract order, each
  step feeding the next (the cart created by `cart.create` is the one `cart.setLines` fills). A
  passing full test marks the draft *tested*; any later edit makes it a plain draft again.
- **Publish** makes a tested version live from the next agent request. **Roll back** makes an
  earlier published version live again. Published versions never change.
- Testing an operation alone never marks a version tested. On a fresh draft it builds on the
  outputs recorded for the version the draft was copied from.

Test runs change data on the platform: they create a real cart and order (and cancel the order at
the end). Point a draft at a staging store when one exists.

## The definition

```jsonc
{
  "baseUrl": "${MOCK_SHOP_URL}/api/v1",          // ${NAME} reads a gateway setting
  "allowedUrls": [],                               // other hosts requests may reach (e.g. an OAuth token URL)
  "auth": { "scheme": "apiKey", "secretRef": "mock-shop-api-key", "headerName": "X-Api-Key" },
  "headers": { "Accept-Language": "{{ input.locale ?? 'en' }}" },
  "variables": { "currency": "GEL" },             // vars.currency in templates
  "paymentPaths": ["hostedPage", "walletToken", "cashOnDelivery", "savedToken"],
  "timeoutSeconds": 10,
  "operations": { "catalog.search": { /* see below */ } },
  "sampleInputs": { "catalog.search": "{ \"query\": \"\" }" }   // test input templates
}
```

The capability manifest (what agents are offered) is derived from which operations are mapped:
a port is *full*, *partial* or *none*, and a version that misses a required operation can't publish.
A payment path is only offered when its payment operations are mapped too.

### Templates

Every string in a request (`path`, `query`, `headers`, `body`) and every mapping `template` is a
[Scriban](https://github.com/scriban/scriban) template, run in a sandbox (no file, network or
reflection access; time and size are capped). Available names:

| Name | Holds |
|---|---|
| `input` | the canonical call (its JSON Schema is on `GET /admin/connector/operations`) |
| `vars` | the definition's `variables` |
| `root` | the whole response body (mappings and error rules) |
| `headers` | the response headers by lower-case name: `headers['cart-token']`, `headers['x-wp-totalpages']` (mappings and error rules) |
| `value` | what the field's `path` selected (mappings) |
| `cart_create`, `order_get`, … | earlier results, by result name (test inputs only) |

Use `| object.to_json` to put a value into a JSON body safely:
`{ "codes": {{ input.codes | object.to_json }} }`. Empty query values are left out of the URL.

### Response mapping

`response` describes how the platform's JSON becomes the canonical output. Each field takes a
JSONPath (`path`), a template (`template`), or both (the template sees the path's result as `value`):

```jsonc
"response": {
  "fields": {
    "items": {
      "path": "$.data[*]",                        // a list: one element per match
      "items": {
        "fields": {
          "id":    { "path": "$.id" },            // relative to each element
          "title": { "path": "$.name" },
          "price": {
            "fields": {
              "amountMinor": { "path": "$.price", "template": "{{ value * 100 | math.round }}" },
              "currency":    { "template": "{{ vars.currency }}" }
            }
          }
        }
      }
    },
    "nextCursor": { "template": "{{ if root.meta.page < root.meta.total_pages }}{{ root.meta.page + 1 }}{{ end }}" }
  }
}
```

Paths are read **relative to their context**: inside a list, `$` is the current element; an object
field with a `path` moves the context for its own fields. Money is always minor units (integers).
The canonical contract is checked when you save: a missing required field or a field the contract
doesn't have is a *problem*, and a version with problems can't be tested.

In the UI, run the operation's test once to record a sample response, focus a field, then click a
value in the sample: its JSONPath, made relative to the field's context, is written for you.

### Error rules

Rules turn platform failures into canonical errors. They are checked top to bottom and the first
match wins, so put conditions above catch-alls:

```jsonc
"errors": [
  { "status": "409", "when": { "path": "$.code", "operator": "equalTo", "value": "insufficient_stock" },
    "code": "outOfStock", "message": "{{ root.message }}" },
  { "status": "409", "code": "conflict" },
  { "status": "5xx", "code": "unavailable" }
]
```

`status` is an exact code or a class (`4xx`, `5xx`). A rule may also match a `200` whose body says
it failed (`"status": "200", "when": { "path": "$.data[*]", "operator": "missing" }` → `notFound`).
Unmatched failures are `unknown`.

## Credentials

Secrets are stored encrypted (AES-256-GCM) in the gateway's key vault and referenced by name
(`secretRef`). They can be replaced or deleted, never read back, and are masked in every recorded
HTTP exchange.

Each secret carries the **hosts it may be sent to** (`shop.example`, or `shop.example:8443` for one port only). The
connector gets a secret only for a request to one of those hosts, and for OAuth only when the token URL's host is
listed too. Only an Admin sets them, because the base URL and the `secretRef` are both the connector editor's choice:
without the binding a draft pointed at another server would be handed any secret in the vault. A new secret has no
hosts. Secrets the gateway uses itself (the SMS provider key, `platform-webhook-secret`) need none, and so can never
reach a connector.

The vault's master key is `KeyVault__MasterKey` (base64 of 32 random bytes:
`openssl rand -base64 32`); it is required outside Development.

| Scheme | Fields |
|---|---|
| `apiKey` | `secretRef`, and `headerName` or `queryParameter` |
| `basic` | `username`, `secretRef` (the password) |
| `oAuth2ClientCredentials` | `clientId`, `secretRef` (client secret), `tokenUrl`, `scope` (tokens are cached until expiry) |
| `hmac` | `secretRef`, `headerName`, `timestampHeader`, `payloadTemplate`, `encoding` (`hex`/`base64`) |

## Outbound safety

Requests only reach the `baseUrl` host and `allowedUrls` (http or https), and never private or
loopback addresses. Development (and the compose stack, for the mock shop) lifts the address rule with
`Connectors__Outbound__AllowPrivateNetworks=true`. Responses are capped in size and time.

## WooCommerce

The **WooCommerce (Store API + companion plugin)** template maps a WooCommerce shop that runs the
[UCP Integrator Connector](../../backend/ucp-integrator-woocommerce-plugin/README.md) plugin: the public Store API for
catalog and cart (the cart ref is its `Cart-Token` header), the plugin's HMAC-signed API for orders, payments,
customers and order changes. To use it:

1. Install and activate the plugin; copy its shared secret from WooCommerce › UCP Integrator.
2. Store the secret under Secrets as `woocommerce-connector-secret` (the connector's HMAC key) and as
   `platform-webhook-secret`, and point the plugin's webhook URL at `/platform/webhooks/orders`. The gateway reads
   the plugin's webhooks with `PlatformWebhooks__SignatureHeader=X-UCP-Signature` and
   `PlatformWebhooks__SignaturePrefix=sha256=` and `PlatformWebhooks__TimestampHeader=X-UCP-Timestamp` (the order is at
   the default `$.order_id`). The vault's `platform-webhook-secret` is the plugin's webhook secret, not its shared secret.
3. Start a draft from the template, set `baseUrl` to `https://<your shop>/wp-json`, run the full test and publish.

The template offers the hosted-page and cash-on-delivery paths, which every shop can carry. Add `walletToken` or
`savedToken` to `paymentPaths` only when the plugin's `GET /wp-json/ucp-integrator/v1/capabilities` reports the
shop's gateways can carry them. Research and edge cases: [`docs/research/woocommerce/REPORT.md`](../research/woocommerce/REPORT.md).

## The mock shop

`backend/ucp-integrator-mock-shop` is a reference platform with a WooCommerce-like REST API: snake_case
JSON, decimal GEL prices, an API key, hosted card payments, wallet tokens, cash on delivery, saved cards
and signed webhooks. The **Mock shop (Generic REST)** template maps all of it and doubles as a worked
example of every feature above.
