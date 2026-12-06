# Flitt AP2 layer: contracts

contract_version: 2026-12-06b

This file is the contract between the Flitt AP2 layer and the parts built by others: the shopping agent, the .NET gateway, and the shop server (the team's mock shop). Every issue that quotes this file repeats the `contract_version` above. Only the orchestrating session edits this file; a change to a contract changes the date.

Where a value is still open, this file says **not yet fixed** at that spot. Nothing else in this file is a guess.

### Changes since 2026-12-06

Every change below describes the routes as built; each was checked against the code or by a call to the running app.

- 3.1: the development registry's names and addresses are fixed; a signature on `GET /shops` is ignored.
- 3.2: an unsigned POST with a body answers 400 `digest_mismatch`; which mistakes are 422 `request_invalid` and which are 400 `limits_invalid`; only the 201 is stored for replay.
- 3.3: `instrument` may be `null` (no card saved at the time of the read).
- 3.4: the 403 body also carries `status: "denied"`; the exact replay answers (201, 202, 403); buy-order line items; the approval address and what the agent sees while it polls (new 3.4.1).
- 3.6: the release answers 200 with the same body as the GET; 409 `token_not_releasable` (with `token_state`) for a redeemed or expired token, not stored.
- 4: an `Idempotency-Key` header sent but not covered: `signature_invalid`, rule `signature.components`.
- 5: the closing hop `typ` `kb+sd-jwt` is confirmed against the delegated SD-JWT draft.
- 6.1: 409 `charge_in_progress` carries `payment_id`; the 202 at the 8-second deadline; `decline_reason` values; a repeat after a refund; the order of the refusal checks.
- 6.3: the 502 `refund_failed` body carries `refund_id`, `record` (an `Error` refund record) and `simulated`; 409 `not_refundable` also for another currency (rule `currency`).
- 6.4: a void of an unknown token is 404 `not_found`; 409 carries `token_state`.
- 9, 8.3: the wallet handler id and URLs and the real registry entries stay open with the gateway's owner, issue [#19](https://github.com/dolmaza/ucp-integrator/issues/19).
- 10.3: an `Error` refund record is issued when a refund ends `failed`; a `Pending` record is never issued.
- 11: the 413 of an oversized callback is `request_invalid`, rule `body.size`; how a signed callback settles a payment.
- 16: issues 17, 18 and 19 added.

## 1. Overview

**What the layer is.** One Python service that holds the person's card, checks the agent's payment mandates against limits the person set once, issues a single-use payment token, and charges or refunds through Flitt (the payment service provider). It runs at `http://localhost:8090` (published on `127.0.0.1` only; containers reach it by its compose service name).

**Who calls it.**
- **The agent** (the shopping agent) calls the **agent door**, `/agent/v1`, with every request signed by its own key (RFC 9421 HTTP message signatures).
- **The person** uses the **user door**: web pages at the same address, to save a card, allow limits and approve a purchase over the limits.
- **The shop server** (the mock shop, called by the gateway) calls the **shop door**, `/shop/v1`, with a Bearer shop key, to charge, read, refund and void.
- **Flitt** calls the **Flitt door**, `/flitt/callback`. Nobody else does.

**Terms, each defined once.**
- **Mandate:** an AP2 record signed as an SD-JWT (a signed JWT plus "disclosures", salted pieces of content whose hashes sit in the JWT). An **open** mandate holds limits set in advance; a **closed** mandate describes one exact purchase.
- **Chain:** an open mandate followed by the closed one, joined by `~~`. The closed one is signed by the agent key that the open one names in `cnf`.
- **Consent key / receipt key:** the layer's two ES256 keys. The consent key signs open mandates (after the person says Yes) and approvals; the receipt key signs receipts and refund records. Both public keys are at `/.well-known/jwks.json`.
- **Agent key:** the agent's own ES256 P-256 key. Its RFC 7638 thumbprint is its key id (`kid`, `keyid`).
- **Checkout JWT:** the checkout signed by the shop's gateway (the gateway's detached `merchant_authorization` attached to the JCS form of the checkout).
- **Checkout hash:** base64url (no padding) of SHA-256 over the checkout JWT string. It is called `transaction_id` in the payment mandate and on the agent door, and `checkout_hash` on the shop door.
- **Payment token:** `ap2t_` plus 43 random base64url characters. Opaque, single use, lives 10 minutes, bound to one checkout hash, one shop, one amount and currency, and the card saved when it was issued.
- **Payment request:** one agent call asking to pay one checkout. It ends `allowed`, `pending_approval`, `approved`, `refused` or `denied`.
- **Receipt:** a JWS signed with the receipt key for a payment; a **refund record** is the same for a refund; an **error receipt** is a receipt with `status: "Error"` returned when the layer denies a payment request.
- **Shop id:** the AP2 merchant id of a shop: the public host name of that shop's gateway. It is the `id` of the shop's registry entry and the `payee.id` in the payment mandate.
- **Amounts** are integers in minor units (tetri): `8000` is 80.00 GEL. Currency is always `GEL`.
- **Times** on every JSON door are RFC 3339 strings in UTC with `Z` and whole seconds, for example `2026-12-06T10:15:00Z`. Times inside JWTs (`iat`, `exp`) are integer seconds.

**One purchase, in order.**
1. *Once, before shopping.* The agent calls `POST /agent/v1/limits/proposals` with its public key and the limits. It shows the person the returned `confirm_url` in the chat, with the first 8 characters of its key id next to it. The person opens the page (a card must be saved first) and presses "Allow these limits". The agent polls `GET /agent/v1/limits/proposals/{id}` every 2 seconds and stores the two open mandates (checkout and payment), the card (`instrument`) and `issuer`.
2. The agent creates a checkout at the shop's gateway (UCP). The answer carries `ap2.merchant_authorization`.
3. The agent attaches that signature to the checkout (the checkout JWT), closes the open checkout mandate (for the gateway) and the open payment mandate (for the layer).
4. The agent calls `POST /agent/v1/payment-requests` with the payment chain and the checkout JWT. Within limits it gets **201** with a payment token. Over a limit it gets **202**: the person approves on the page, and the agent reads the token from `GET /agent/v1/payment-requests/{id}`.
5. The agent calls the gateway's `complete_checkout` with the checkout chain in `ap2.checkout_mandate` and the token in `payment.instruments[0].credential.token`.
6. The gateway verifies the checkout mandate and passes the token and the checkout hash to the shop.
7. The shop calls `POST /shop/v1/charges`. **On the shop door only 200 means paid.**
8. If the gateway refuses the complete, the agent calls `POST /agent/v1/payment-requests/{id}/release` so the reserved budget comes back.

## 2. Rules for every JSON door

- Requests and answers are JSON (`Content-Type: application/json`).
- Every answer carries `X-Request-Id`. Quote it when reporting a problem.
- A body over 256 KiB is refused: **400** `request_invalid`, rule `body.size`.
- These errors can come from any route and are not repeated per route: 400 `request_invalid` (`body.size`), 404 `not_found`, 405 `method_not_allowed`, 503 `busy` (`Retry-After: 1`), 500 `internal_error`.
- Ids: proposals `lp_…`, mandate sets `ms_…`, payment requests `pr_…`, payments `pay_…`, refunds `rf_…`, cards `card_…`.

### 2.1 The error body

Every error on every JSON door has this body. Route-specific ids (for example `payment_id`, `payment_request_id`, `token_state`, `live_payment_request_id`, `psp_code`, `decline_reason`, `simulated`, `receipt`) sit at the top level, beside `error`.

```json
{
  "error": {
    "code": "mandate_expired",
    "rule": "time.exp",
    "message": "The closed payment mandate expired at 2026-12-06T10:05:00Z",
    "fix": "Close the mandate again and send a new request with a new Idempotency-Key",
    "retryable": false,
    "side_effects": "none",
    "request_id": "…",
    "doc": "CONTRACTS.md#err-mandate_expired"
  }
}
```

| Field | Type | Always present | Meaning |
|---|---|---|---|
| `code` | string | yes | one code of the error table (section 13) |
| `rule` | string or null | yes | the broken rule, field path or constraint type |
| `message` | string | yes | plain text for a person; never holds token text |
| `fix` | string | yes | the fixed sentence for this code (section 13): the next call to make, or what a person must do |
| `retryable` | boolean | yes | `true`: the same call may be sent again |
| `retry_after_seconds` | integer | no | present for `busy` (1), `charge_in_progress` (2), `refund_in_progress` (2); the `Retry-After` header carries the same value |
| `side_effects` | `"none"`, `"complete"` or `"unknown"` | yes | `"unknown"`: something may have happened (for example a charge); read the status before any retry |
| `expected`, `received` | string | no | present only when the check compares two values; never token text |
| `request_id` | string | yes | equals the `X-Request-Id` header |
| `doc` | string | yes | `CONTRACTS.md#err-<code>`, a link into section 13 |

This is the layer's own shape, not RFC 9457.

### 2.2 Idempotency

- Every agent-door POST and the shop-door refund need an `Idempotency-Key` header holding a new UUID.
- The same key with the same body returns the stored answer. The same key with a different body: 422 `idempotency_key_reused`.
- `POST /agent/v1/payment-requests` stores only final answers (201, 202, 403). A 5xx answer and 409 `card_not_saved` are not stored, so the same key may be sent again.
- After a deny, a release or an expiry, the next attempt needs a **new** key.
- A shop-door charge needs no key: it is idempotent by token. The same token, shop, hash and amount replays the same status and body; any difference is 409.
- A shop-door void needs no key: it is idempotent by its nature.

## 3. Agent door, base `/agent/v1`

Caller: the shopping agent. Every route except `GET /shops` is signed (section 4).

Headers on every signed call:

| Header | When | Value |
|---|---|---|
| `Signature-Input`, `Signature` | every call | RFC 9421, section 4 |
| `Content-Type` | with a body | `application/json` |
| `Content-Digest` | with a body | `sha-256=:<base64 of SHA-256 of the body bytes>:` (RFC 9530) |
| `Idempotency-Key` | every POST | a new UUID |

Every signed route can also answer: 400 `digest_mismatch`; 401 `signature_missing`, `signature_invalid`, `key_not_found`. A signed route that reads a record answers 404 `not_found` when the record was made by another agent key.

### 3.1 `GET /agent/v1/shops`

- Unsigned; anyone may call it. No body. A signature, if sent, is ignored.
- 200: the shops of the registry, in file order.

| Field | Type | Meaning |
|---|---|---|
| `shops[].id` | string | shop id (AP2 merchant id, the gateway's public host name) |
| `shops[].name` | string | shop name, as the person sees it on the pages |
| `shops[].website` | string | shop web site |
| `shops[].gateway_url` | string | the gateway's base URL |

Response:
```json
{"shops": [
  {"id": "mock-gateway-a.localhost", "name": "Shop A", "website": "http://mock-gateway-a.localhost:8091", "gateway_url": "http://mock-gateway-a.localhost:8091"},
  {"id": "mock-gateway-b.localhost", "name": "Shop B", "website": "http://mock-gateway-b.localhost:8091", "gateway_url": "http://mock-gateway-b.localhost:8091"}
]}
```
These are the values of the development registry (`config/shops.dev.toml`). The entries for the real gateways are in section 9.

### 3.2 `POST /agent/v1/limits/proposals`

Proposes limits. The request must be signed by the key whose public half is in `agent_jwk` (proof of possession). That key becomes the `cnf.jwk` of the open mandates.

Body:

| Field | Type | Required | Rule (error `limits_invalid` unless said otherwise) |
|---|---|---|---|
| `agent_jwk` | object | yes | public EC P-256 JWK; only `kty`, `crv`, `x`, `y` are kept. A `d` or any other private member: rule `agent_jwk` |
| `kind` | `"general"` or `"buy_order"` | yes | other values: 422 `request_invalid`, rule `kind` |
| `currency` | string | yes | must be `"GEL"`: rule `currency` |
| `amount_min` | integer, minor units | no | 1 to 10^12; more than `amount_max`: rule `amount_min` |
| `amount_max` | integer, minor units | yes | per-purchase maximum, 1 to 10^12: rule `amount_max` |
| `budget_max` | integer, minor units, or null | no | total limit, 1 to 10^12: rule `budget_max`. Absent or `null`: no total limit |
| `shop_ids` | array of strings | yes | registry ids; empty, or an unknown id: rule `shop_ids` |
| `line_items` | array of `{"id": string, "acceptable_items": [{"id": string, "title": string}], "quantity": integer}` | no | only with `kind: "buy_order"`; on `general`: rule `line_items`. Each entry needs an `id`, a `quantity` of 1 or more and at least one acceptable item with an `id`: rule `line_items`. Titles are stripped like `note` and cut to 80 characters |
| `valid_days` | integer | no, default 7 | 1 to 30: rule `valid_days`. The open mandates expire after this many days |
| `note` | string | no | at most 200 characters: rule `note`. Shown to the person as "Text from the agent, not verified"; control and direction characters are stripped |

Answers:

| Status | Body |
|---|---|
| 201 | `{"proposal_id", "status": "proposed", "confirm_url", "expires_at", "issuer"}` |
| 400 `limits_invalid` | error body; `rule` as above |
| 422 `request_invalid`, `idempotency_key_missing`, `idempotency_key_reused` | error body |
| 400 `digest_mismatch`; 401 `signature_missing`, `signature_invalid`, `key_not_found` | error body |

- **422 against 400.** 422 `request_invalid` (rule = the field path) when the body is not JSON (rule `body`), a required field is missing (an absent `amount_max` included), `kind` is another value, or a field has the wrong JSON type (for example `shop_ids` not a list). 400 `limits_invalid` (rule = the field) when a value is out of range, and also when an amount or `valid_days` is not a JSON integer (a string, a float, `true`, or `null` for `amount_max`).
- **Order of checks:** signature, then `Idempotency-Key`, then the stored answer, then the body. An unsigned POST with a body answers 400 `digest_mismatch` (it has no `Content-Digest`); an unsigned GET answers 401 `signature_missing`.
- The key in `agent_jwk` must have the thumbprint of the signature's `keyid`, else 401 `key_not_found`. `kty` must be `EC` and `crv` `P-256` (rule `agent_jwk`).
- Only the 201 is stored: a repeat with the same key and body returns it unchanged. A 400 or 422 is computed again on a repeat.
- `shop_ids` are de-duplicated, order kept.
- `confirm_url` is `<PUBLIC_BASE_URL>/limits/{proposal_id}`. Show it to the person with the first 8 characters of your key id; the page shows the same 8 characters.
- `expires_at`: the proposal must be confirmed within 30 minutes.
- `issuer`: the value the closing payment hop must carry in `aud` (the layer's `AP2_ISSUER`, by default its public base URL).

Request (headers shortened):
```
POST /agent/v1/limits/proposals
Content-Type: application/json
Idempotency-Key: 0f6c1f43-7f43-4d8e-9a55-1c2a3b4c5d6e
Content-Digest: sha-256=:…:
Signature-Input: sig1=("@method" "@authority" "@path" "content-type" "content-digest" "idempotency-key");created=1796552100;keyid="…"
Signature: sig1=:…:
```
```json
{"agent_jwk": {"kty": "EC", "crv": "P-256", "x": "…", "y": "…"},
 "kind": "general", "currency": "GEL", "amount_max": 10000, "budget_max": 20000,
 "shop_ids": ["mock-gateway-a.localhost", "mock-gateway-b.localhost"], "valid_days": 7,
 "note": "Weekly groceries"}
```
Response 201:
```json
{"proposal_id": "lp_…", "status": "proposed",
 "confirm_url": "http://localhost:8090/limits/lp_…",
 "expires_at": "2026-12-06T10:45:00Z", "issuer": "http://localhost:8090"}
```

### 3.3 `GET /agent/v1/limits/proposals/{proposal_id}`

Reads a proposal. Only the key that proposed it may read it; any other key gets 404 `not_found`. Poll every 2 seconds until `status` is not `proposed`.

| Field | Type | Present | Meaning |
|---|---|---|---|
| `status` | `proposed`, `confirmed`, `refused`, `expired` | always | a `proposed` proposal past `expires_at` reads `expired` |
| `mandate_set_id` | string | once confirmed | |
| `mandates.checkout` | string | once confirmed | the open checkout mandate as issued, `R~Dc~D1~…~` |
| `mandates.payment` | string | once confirmed | the open payment mandate as issued |
| `instrument` | `{"id", "type", "description"}` or `null` | once confirmed | the card saved **now**, read on each GET (it is not stored with the limits); goes into the closed payment mandate's `payment_instrument`. `null` when no card is saved at the time of the read |
| `issuer` | string | always | the `aud` of the closing payment hop |

Errors: 404 `not_found`; 400/401 signature codes.

Read the proposal again after a deny with rule `payment_instrument`: the person replaced the card, and `instrument` has changed.

Response 200:
```json
{"status": "confirmed", "mandate_set_id": "ms_…",
 "mandates": {"checkout": "eyJ…~WyJ…~WyJ…~", "payment": "eyJ…~WyJ…~WyJ…~"},
 "instrument": {"id": "card_…", "type": "card", "description": "…"},
 "issuer": "http://localhost:8090"}
```

### 3.4 `POST /agent/v1/payment-requests`

Asks to pay one checkout. The request's `keyid` must equal the thumbprint of the open payment mandate's `cnf.jwk`.

Body:

| Field | Type | Required | Meaning |
|---|---|---|---|
| `payment_mandate` | string | yes | the payment chain `open~~closed`, as `ap2_mandates.mandates.close_payment` returns it (section 5) |
| `checkout_jwt` | string | yes | the attached checkout JWT, as `ap2_mandates.checkout_jwt.attach` returns it |

Answers:

| Status | When | Body and headers |
|---|---|---|
| 201 | within every limit; budget reserved, token issued | `{"payment_request_id", "status": "allowed", "token", "token_expires_at"}`. The token can be charged at once |
| 202 | a limit is broken; nothing is reserved; the person must approve | `{"payment_request_id", "status": "pending_approval", "approval_url", "broken_limits": [{"rule", "limit", "requested"}], "approval_expires_at"}`; header `Retry-After: 2`. A `payment.budget` entry also carries `spent` and `remaining`. Every broken limit is listed. The approval lasts 15 minutes |
| 403 | denied | `{"error": {…}, "payment_request_id", "status": "denied", "receipt"}`. `receipt` is a signed error receipt (section 10); it is absent when the deny is at rows 1 and 2 of the check order (chain malformed, root key or root signature wrong). The request is stored as `denied`, so it can be read with the GET |
| 403 `transaction_replayed` | this checkout already has a live payment request | as a deny, plus `live_payment_request_id` when the live request was made by the same agent key |
| 409 `card_not_saved` | no saved card | error body; no record, no receipt; the same key works once a card is saved |
| 503 `gateway_unreachable` | the shop's gateway profile could not be fetched | error body; `retryable: true`; not stored |
| 422 `request_invalid`, `idempotency_key_missing`, `idempotency_key_reused` | | error body |
| 400 `digest_mismatch`; 401 `signature_missing`, `signature_invalid`, `key_not_found` | | error body |

Deny codes and rules (all 403; the full list of rules is in section 13):

| Check | Code | Rule |
|---|---|---|
| chain shape: 2 tokens, at most 64 KiB, at most 64 disclosures per token, disclosures resolve, no trailing Key Binding JWT | `mandate_invalid_signature` | `chain.*`, `token.*`, `mandate.disclosures` |
| root `kid` is the layer's consent key; root `typ` `dc+sd-jwt`; root signature | `agent_missing_key` / `mandate_invalid_signature` | `root.kid` / `root.typ`, `root.signature` |
| the open payment mandate is one the layer issued and its set is active | `mandate_scope_mismatch` | `mandate.unknown` |
| the open mandate's `cnf.jwk` is the signing agent key | `mandate_invalid_signature` | `agent.key_mismatch` |
| closing hop: `typ` `kb+sd-jwt`, signed by the `cnf` key, `sd_hash`, no `cnf`, `aud` = `issuer`, `nonce` = `transaction_id` | `mandate_invalid_signature` | `hop.typ`, `hop.signature`, `hop.sd_hash`, `cnf`, `hop.aud`, `hop.nonce` |
| `iat` and `exp` of both tokens, 5 minutes skew | `mandate_expired` | `time.iat`, `time.exp` |
| `vct` values; open claims unchanged in the closed content | `mandate_scope_mismatch` | `vct`, `claim.<name>`, `content` |
| `payee.id` is a registered shop | `mandate_scope_mismatch` | `payee.unregistered` |
| checkout JWT verifies under that shop's gateway `keys[]` | `merchant_authorization_invalid` | `checkout.kid`, `checkout.signature` |
| `transaction_id` = checkout hash of `checkout_jwt` | `mandate_scope_mismatch` | `transaction_id` |
| checkout currency and the one `totals` entry of type `total` equal `payment_amount`; a total of 0, no total entry or two total entries fail; amount 1 to 10^12; currency `GEL` and equal to the limits' currency | `mandate_scope_mismatch` | `payment_amount` |
| checkout fits the open checkout mandate | `mandate_scope_mismatch` | `checkout.allowed_merchants`, `checkout.line_items` |
| no card is saved (checked before the instrument row) | `card_not_saved` (409, no record, no receipt) | null |
| payee allowed; reference; card | `mandate_scope_mismatch` | `payment.allowed_payees`, `payment.reference`, `payment_instrument` |
| a constraint type the layer does not know | `mandate_scope_mismatch` | the type |
| checkout hash already live | `transaction_replayed` | null |

Limits that pause instead of deny (202): `payment.amount_range` (per-purchase range), `payment.budget` (total), `payment.agent_recurrence` (stage 3). A deny always wins over a pause. `broken_limits[].limit` and `requested` are minor units; a `payment.budget` entry adds `spent` and `remaining` as they were when the request was checked.

**Buy orders.** When the limits were proposed with `kind: "buy_order"`, the checkout's lines must fit `line_items` exactly (rule `checkout.line_items`). The layer reads each checkout line as `line_items[].item.id` and `line_items[].quantity`, as the gateway does. Every requested unit must be covered, nothing extra may be bought, and only the `acceptable_items` the agent disclosed count. A line without a string `item.id` or with a quantity that is not a positive integer is a deny with the same rule.

A repeat with the same `Idempotency-Key` and body returns the first status code, rebuilt from the stored request (no new audit entry):
- 201: the same body while the token is `issued` and not past `token_expires_at`; otherwise `"token": null`, with the same `token_expires_at`.
- 202: the 202 shape with `status` set to the request's current state (`pending_approval`, `approved` or `refused`), and `Retry-After: 2`.
- 403: the same `payment_request_id`, `status`, `receipt`, code, rule and message. `expected` and `received` are not stored, so they are absent. `live_payment_request_id` is looked up again.
- 409 `card_not_saved`, 422 and 503 are not stored; the same key may be sent again.

Request:
```json
{"payment_mandate": "eyJ…~WyJ…~WyJ…~~eyJ…~WyJ…~", "checkout_jwt": "eyJ…"}
```
Response 201:
```json
{"payment_request_id": "pr_…", "status": "allowed", "token": "ap2t_…", "token_expires_at": "2026-12-06T10:25:00Z"}
```
Response 202 (header `Retry-After: 2`):
```json
{"payment_request_id": "pr_…", "status": "pending_approval",
 "approval_url": "http://localhost:8090/approvals/pr_…",
 "broken_limits": [{"rule": "payment.budget", "limit": 20000, "requested": 8000, "spent": 14000, "remaining": 6000}],
 "approval_expires_at": "2026-12-06T10:30:00Z"}
```
Response 403:
```json
{"payment_request_id": "pr_…", "status": "denied",
 "error": {"code": "mandate_scope_mismatch", "rule": "payment.allowed_payees",
           "message": "The payee is not in the allowed payees of the open payment mandate",
           "fix": "The purchase is outside your limits (see rule); change the purchase or propose new limits, then send it again with a new Idempotency-Key",
           "retryable": false, "side_effects": "none",
           "request_id": "…", "doc": "CONTRACTS.md#err-mandate_scope_mismatch"},
 "receipt": "eyJ…"}
```

#### 3.4.1 The approval, and what the agent sees while it polls

- `approval_url` is `<PUBLIC_BASE_URL>/approvals/{payment_request_id}`. Show it to the person, then poll `GET /agent/v1/payment-requests/{id}` every 2 seconds until `status` is not `pending_approval`. The GET does not repeat `approval_url`.
- The page needs the person's sign-in. It shows the shop, the items and total as the shop signed them, the first 8 characters of the agent key, one sentence per broken limit, and two buttons: "Approve this one purchase" and "Refuse".
- While the person has not answered: `status: "pending_approval"`, with `broken_limits` and `approval_expires_at`; no token.
- **Approved:** `status: "approved"` with `token`, `token_expires_at` and `token_state: "issued"`. The token is charged exactly like a 201's. It is bound to the card saved at the moment of approval. The layer signs an approval mandate with its consent key; the receipt's `reference` is the hash of that mandate, not of the agent's closing hop. An approval may take the budget over its limit by this one purchase.
- **Refused:** `status: "refused"`, no token. This happens when the person presses Refuse, when nobody answers within 15 minutes (`approval_expires_at`), or when the agent releases the request. To try again, send a new payment request with a new `Idempotency-Key`.
- If no card is saved, or the limits are no longer active, an approval is not taken: the request stays `pending_approval` and the page says why.

### 3.5 `GET /agent/v1/payment-requests/{payment_request_id}`

Reads a payment request. Only the key that made it may read it; any other key gets 404 `not_found`.

| Field | Type | Present | Meaning |
|---|---|---|---|
| `status` | `allowed`, `pending_approval`, `approved`, `refused`, `denied` | always | `approved`: the person approved; a token was issued |
| `token` | string | while `token_state` is `issued` | the payment token |
| `token_expires_at` | RFC 3339 | once a token was issued | |
| `token_state` | `issued`, `redeemed`, `released`, `expired` | once a token was issued | an `issued` token past `token_expires_at` already reads `expired` |
| `payment` | `{"payment_id", "status", "receipt"?}` | once the shop charged | `status` is the payment's state (section 6.2: `charging`, `charged`, `declined`, `needs_review`, `refunded`); `receipt` once one is stored |
| `broken_limits` | array | when a limit was broken | as in the 202 |
| `error` | object | when `denied` | the error object of the 403 (code, rule, message), with this GET's own `request_id` |
| `approval_expires_at` | RFC 3339 | when an approval was asked | |

Errors: 404 `not_found`; 400/401 signature codes.

Response 200:
```json
{"status": "approved", "token": "ap2t_…", "token_expires_at": "2026-12-06T10:25:00Z", "token_state": "issued",
 "broken_limits": [{"rule": "payment.budget", "limit": 20000, "requested": 8000, "spent": 14000, "remaining": 6000}],
 "approval_expires_at": "2026-12-06T10:30:00Z"}
```
Response 200 (after the charge):
```json
{"status": "allowed", "token_expires_at": "2026-12-06T10:25:00Z", "token_state": "redeemed",
 "payment": {"payment_id": "pay_…", "status": "charged", "receipt": "eyJ…"}}
```

### 3.6 `POST /agent/v1/payment-requests/{payment_request_id}/release`

Gives the token back when the purchase will not happen; the reserved budget returns. Only the key that made the request may release it (404 `not_found` otherwise). Needs `Idempotency-Key`.

Body: `{"reason": "complete_refused" | "abandoned" | "price_changed" | "out_of_stock"}`, required.

| Status | When | Body |
|---|---|---|
| 200 | the token was `issued` and is now released, or was already released | the body of `GET /agent/v1/payment-requests/{id}` after the release, with `token_state: "released"` |
| 200 | the request has no token: a `pending_approval` request becomes `refused`; any other state (for example `denied`) is left as it is | the body of the GET; `status` holds the current state |
| 409 `token_not_releasable` | the token is `redeemed` or `expired` | error body plus `token_state` at the top level |
| 404 `not_found` | another agent key, or unknown id | error body |
| 422 `request_invalid` (rule `body` or `reason`), `idempotency_key_missing`, `idempotency_key_reused` | | error body |

- The 200 is stored under the `Idempotency-Key`: a repeat returns it, and the same key with another body (or another request id) is 422 `idempotency_key_reused`. The 409 is not stored; it is computed again.
- A token past its expiry is swept first, so it answers 409 with `token_state: "expired"`, not 200.

Request:
```json
{"reason": "complete_refused"}
```
Response 200:
```json
{"status": "allowed", "token_expires_at": "2026-12-06T10:25:00Z", "token_state": "released"}
```
Response 409:
```json
{"error": {"code": "token_not_releasable", "rule": null, "message": "the token is redeemed",
           "fix": "The token was already redeemed or has expired; nothing is left to release",
           "retryable": false, "side_effects": "none", "request_id": "…", "doc": "CONTRACTS.md#err-token_not_releasable"},
 "token_state": "redeemed"}
```

## 4. How the agent signs requests

**Working example:** the mock agent in `backend/python/services/mock-client` (import `mock_client`) signs every agent-door call this way. curl cannot sign RFC 9421, so use the mock agent's code as the reference for agent-door calls.

- Use `ap2_mandates.httpsig.SignAuth` on an `httpx2` client: `httpx2.AsyncClient(auth=SignAuth(agent_private_jwk, include_alg=False))`. It adds `Content-Digest`, `Signature-Input` and `Signature`.
- Algorithm `ecdsa-p256-sha256`, label `sig1`.
- `keyid` = the RFC 7638 thumbprint of the agent's public JWK (`ap2_mandates.keys.kid_of`).
- **No `alg` parameter** in `Signature-Input` when the same key also signs UCP requests (`include_alg=False`).
- `created` is required: at most 300 seconds old, at most 60 seconds in the future (rule `signature.created`; the message gives the server's time and the allowed age).
- Covered components, in this order: `@method`, `@authority`, `@path`; `@query` when the URL has a query; `content-type` and `content-digest` when there is a body; `idempotency-key` when the header is sent. Sending `content-digest` without covering it is refused (`signature_invalid`, rule `signature.components`); sending `idempotency-key` without covering it is refused the same way (`signature_invalid`, rule `signature.components`).
- One signature per request: two `Signature` labels are refused (`signature_invalid`, rule `signature.multiple`).
- `Content-Digest` is `sha-256` over the exact body bytes (RFC 9530). It is checked before anything else: 400 `digest_mismatch`.
- The key is found by `keyid`: the proposal's `agent_jwk` on `POST /limits/proposals`; afterwards the keys of stored proposals and mandate sets. An unknown `keyid`: 401 `key_not_found`.

Example headers:
```
Content-Type: application/json
Idempotency-Key: 0f6c1f43-7f43-4d8e-9a55-1c2a3b4c5d6e
Content-Digest: sha-256=:…:
Signature-Input: sig1=("@method" "@authority" "@path" "content-type" "content-digest" "idempotency-key");created=1796552100;keyid="…"
Signature: sig1=:…:
```

## 5. The mandates the agent builds

The layer issues the two open mandates when the person allows the limits (section 3.3). Per purchase the agent builds two chains with the package `ap2-mandates` (import `ap2_mandates`). Function names are frozen, and the package is complete.

| Step | Function | Key arguments |
|---|---|---|
| Attach the gateway's signature to the checkout | `ap2_mandates.checkout_jwt.attach(checkout, merchant_authorization) -> str` | `checkout`: the UCP checkout as returned; `merchant_authorization`: `checkout["ap2"]["merchant_authorization"]`, a detached JWS `header..signature` |
| Checkout hash | `ap2_mandates.checkout_jwt.checkout_hash(checkout_jwt) -> str` | |
| Close the checkout mandate (for the gateway) | `ap2_mandates.mandates.close_checkout(open_checkout, *, agent_key, checkout_jwt, aud, now, nonce=None) -> str` | `aud`: the gateway's public base URL; `nonce`: 16 random bytes, base64url, by default |
| Close the payment mandate (for the layer) | `ap2_mandates.mandates.close_payment(open_payment, *, agent_key, transaction_id, payee, payment_amount, payment_instrument, aud, now, execution_date=None, pisp=None) -> str` | `transaction_id`: the checkout hash; `payee`: `Payee(id=<shop id>, name, website)`; `payment_amount`: `PaymentAmount(amount=<minor units>, currency="GEL")`; `payment_instrument`: `PaymentInstrument(id, type, description)` from the proposal's `instrument`; `aud`: the proposal's `issuer`. The hop `nonce` is set to `transaction_id` |
| Sign requests | `ap2_mandates.httpsig.SignAuth(private_jwk, *, include_alg=True, label="sig1")` | section 4 |
| New key | `ap2_mandates.keys.generate_es256()`; public half `ap2_mandates.keys.public_jwk(jwk)` | |

`Payee`, `PaymentAmount` and `PaymentInstrument` are in `ap2_mandates.constraints`. Both close functions take the open mandate exactly as the proposal returned it (or with nested disclosures left out) and return the chain `R~Dc~…~~H~Dcl~…~`. `now` is integer seconds.

Format summary (the full format is in the package's docstrings):

| Token | Header | Signed by | Content `vct` |
|---|---|---|---|
| open checkout (root) | `{"alg":"ES256","typ":"dc+sd-jwt","kid":<consent kid>}` | layer consent key | `mandate.checkout.open.1` |
| open payment (root) | same | layer consent key | `mandate.payment.open.1` |
| closed checkout (hop) | `{"alg":"ES256","typ":"kb+sd-jwt"}`; claims `sd_hash`, `iat`, `aud` (gateway base URL), `nonce` | agent key | `mandate.checkout.1` |
| closed payment (hop) | `{"alg":"ES256","typ":"kb+sd-jwt"}`; claims `sd_hash`, `iat`, `aud` (= `issuer`), `nonce` (= `transaction_id`) | agent key | `mandate.payment.1` |

- The closed payment content: `{"vct": "mandate.payment.1", "transaction_id", "payee": {"id", "name", "website"}, "payment_amount": {"amount", "currency"}, "payment_instrument": {"id", "type", "description"?}, "iat", "exp"}`; it expires 10 minutes after `iat`.
- `payment_amount.amount` must equal the checkout's `totals` entry of type `total` (minor units) and the checkout `currency`.
- No trailing Key Binding JWT, and no intermediate hop: a chain is exactly open plus closed.
- The closing hop's `typ` is `kb+sd-jwt`, the value AP2 v0.2's examples show and the delegated SD-JWT draft names (sections 5.1.4 and 6). The layer also accepts `kb-sd-jwt` on input; `kb-sd-jwt+kb` is refused (rule `hop.typ`).

Calling the gateway's `complete_checkout`:
- `ap2.checkout_mandate` = the checkout chain from `close_checkout`.
- `payment.instruments[0]` = `{"handler_id": <the AP2 wallet handler id>, "type": "card", "credential": {"token": "ap2t_…"}}`. The `handler_id` value is **not yet fixed** (it is the id under which the gateway registers the handler of section 8.3); it is open with the gateway's owner in issue [#19](https://github.com/dolmaza/ucp-integrator/issues/19).

Agent obligations:
- One ES256 P-256 key; `kid` = RFC 7638 thumbprint.
- Its UCP profile `keys[]` lists the layer's consent public key (from `/.well-known/jwks.json`, the entry with `ap2_role: "consent"`, with `ap2_role` removed), because the gateway takes the root key from the agent's profile by `kid`.
- Calls `release` when the gateway refuses the complete.
- On a deny with rule `payment_instrument`, reads the proposal again.

## 6. Shop door, base `/shop/v1`

Caller: the shop server. Auth: `Authorization: Bearer <shop key>`. The layer stores only the key's SHA-256 hex (registry, section 9). A key identifies one shop; a shop sees only its own tokens and payments. A bad or missing key: 401 `shop_key_invalid`.

**On the shop door only 200 means paid.** A 202, a timeout or an error with `side_effects: "unknown"` is never a failure: the order stays on hold (section 7).

In the curl lines: `LAYER=http://localhost:8090` (or the compose service name inside compose) and `SHOP_KEY` = the raw shop key.

### 6.1 `POST /shop/v1/charges`

Redeems the token and charges the saved card. No `Idempotency-Key`; idempotent by token.

Body, every field required:

| Field | Type | Meaning |
|---|---|---|
| `token` | string | the payment token from `credential.token` |
| `checkout_hash` | string | the checkout hash the gateway passes after verifying the checkout mandate |
| `amount` | integer, minor units | the order total |
| `currency` | string | `GEL` |
| `shop_order_ref` | string | the shop's own order id |

Answers (the layer answers within 8 seconds; use a 9-second client timeout):

| Status | When | Body and headers |
|---|---|---|
| 200 | paid (`charged`) | `{"payment_id", "status": "charged", "receipt", "simulated"}` |
| 202 | the outcome is not yet confirmed (`needs_review`), or the 8-second deadline passed while Flitt is still answering | `{"status": "needs_review", "payment_id", "status_url"}`; header `Retry-After: 2`; `status_url` = `/shop/v1/payments/{payment_id}` (a path on the layer). After the deadline the payment may still read `charging`; the charge finishes on its own |
| 402 `charge_declined` | Flitt declined, the demo decline switch, or the card was replaced | error body plus `payment_id`, `decline_reason`, `simulated`. `decline_reason` is Flitt's `order_status` (`declined`, `expired`), `card_replaced`, `psp_not_reached` (Flitt does not know the order 30 seconds or more after it was sent) or `Simulated decline (demo switch)` |
| 502 `psp_error` | Flitt rejected the request itself | error body plus `psp_code`; `side_effects: "none"` |
| 502 `psp_unavailable` | Flitt refused the connection; nothing was sent | error body; `side_effects: "none"`, `retryable: true` |
| 409 `charge_in_progress` | the first call with this token is still running | error body plus `payment_id`; header `Retry-After: 2`; `side_effects: "unknown"` |
| 409 `token_released`, `checkout_mismatch`, `amount_mismatch` | | error body |
| 410 `token_expired` | | error body |
| 404 `token_unknown` | | error body |
| 403 `token_wrong_shop` | the token was issued for another shop | error body |
| 401 `shop_key_invalid` | | error body |
| 422 `request_invalid` | a field is missing or has the wrong type | error body, `rule` = the field |

A repeat with the same token, shop, hash and amount replays the first status and body, whatever the state. A repeat after the payment was refunded still answers 200 with `status: "charged"`; `GET /shop/v1/payments/{id}` shows `refunded`. `shop_order_ref` is not compared on a repeat.

When the token cannot be redeemed, the checks run in this order: unknown token (404 `token_unknown`), another shop's token (403 `token_wrong_shop`), another checkout hash (409 `checkout_mismatch`), another amount or currency (409 `amount_mismatch`, with `expected` and `received` such as `8000 GEL`), already redeemed (the replay above), released (409 `token_released`), expired (410 `token_expired`). None of these changes anything.

```
curl -sS -X POST "$LAYER/shop/v1/charges" -H "Authorization: Bearer $SHOP_KEY" -H "Content-Type: application/json" -d '{"token":"ap2t_…","checkout_hash":"…","amount":8000,"currency":"GEL","shop_order_ref":"order-1042"}'
```
Request:
```json
{"token": "ap2t_…", "checkout_hash": "…", "amount": 8000, "currency": "GEL", "shop_order_ref": "order-1042"}
```
Response 200:
```json
{"payment_id": "pay_…", "status": "charged", "receipt": "eyJ…", "simulated": false}
```
Response 202:
```json
{"status": "needs_review", "payment_id": "pay_…", "status_url": "/shop/v1/payments/pay_…"}
```
Response 402:
```json
{"payment_id": "pay_…", "decline_reason": "Simulated decline (demo switch)", "simulated": true,
 "error": {"code": "charge_declined", "rule": null, "message": "The payment was declined",
           "fix": "The payment was declined (see decline_reason); the agent must request a new payment",
           "retryable": false, "side_effects": "none", "request_id": "…", "doc": "CONTRACTS.md#err-charge_declined"}}
```

### 6.2 `GET /shop/v1/payments/{payment_id}`

Reads a payment. Another shop's payment: 404 `not_found`. Always 200 for a found payment.

| Field | Type | Present | Meaning |
|---|---|---|---|
| `payment_id` | string | always | |
| `status` | `charging`, `charged`, `declined`, `needs_review`, `refunded` | always | the row's real state. `charging` and `needs_review` are not final; read again after 2 seconds. The layer settles them by reading Flitt's order status on each reconciler run (every 30 seconds by default, `RECONCILER_INTERVAL_SECONDS`), for 24 hours; after that, look the order up in Flitt's portal |
| `receipt` | string | once `charged` | the signed receipt |
| `decline_reason` | string | when `declined` | |
| `simulated` | boolean | always | `true` when the charge did not go to Flitt |
| `refunded` | integer, minor units | always | amount refunded so far (refunds that are `done`) |
| `refunds` | array of `{"refund_id", "amount", "status"}` | always | every refund, oldest first; `status` is `pending`, `done`, `failed` or `unknown` |

```
curl -sS "$LAYER/shop/v1/payments/pay_…" -H "Authorization: Bearer $SHOP_KEY"
```
Response 200:
```json
{"payment_id": "pay_…", "status": "charged", "receipt": "eyJ…", "simulated": false,
 "refunded": 3000, "refunds": [{"refund_id": "rf_…", "amount": 3000, "status": "done"}]}
```

### 6.3 `POST /shop/v1/payments/{payment_id}/refunds`

Refunds all or part of a charged payment. Needs `Idempotency-Key`; a repeat with the same key and body returns the answer rebuilt from the refund (for a refund that is not final, the reversal is asked again under the same id, which Flitt treats as one reversal). At most one refund per payment may be unfinished at a time. A refund of a simulated payment is always simulated. The layer answers within 8 seconds; after that it answers 202 with the refund's current state.

Body:

| Field | Type | Required | Meaning |
|---|---|---|---|
| `amount` | integer, minor units | yes | 1 to 10^12 (a JSON integer, else 422 `request_invalid`, rule `amount`); at most the amount not yet refunded |
| `currency` | string | yes | `GEL` |
| `reason` | string | no | free text, at most 200 characters; kept in the audit log only |

| Status | When | Body and headers |
|---|---|---|
| 200 | refund `done` | `{"refund_id", "status": "done", "record", "simulated"}`; `record` is the signed refund record |
| 202 | refund `pending` or `unknown` | `{"refund_id", "status": "pending" \| "unknown", "simulated"}`; header `Retry-After: 2`. Read `GET /shop/v1/payments/{payment_id}` until the refund in `refunds[]` is `done` or `failed` |
| 502 `refund_failed` | Flitt reported the reversal failed, refused it, or could not be reached on any of three tries | error body plus `refund_id`, `record` (the signed refund record with `status: "Error"`) and `simulated` |
| 409 `not_refundable` | payment not charged (rule `state`), amount more than remains (rule `amount`, `expected` such as `at most 5000 GEL`), or another currency than the payment's (rule `currency`, with `expected` and `received`) | error body |
| 409 `refund_in_progress` | another refund of this payment is `pending` or `unknown` | error body; header `Retry-After: 2` |
| 404 `not_found` | unknown payment or another shop's | error body |
| 422 `idempotency_key_missing`, `idempotency_key_reused`, `request_invalid` | | error body |
| 401 `shop_key_invalid` | | error body |

```
curl -sS -X POST "$LAYER/shop/v1/payments/pay_…/refunds" -H "Authorization: Bearer $SHOP_KEY" -H "Content-Type: application/json" -H "Idempotency-Key: $(uuidgen)" -d '{"amount":3000,"currency":"GEL","reason":"one item returned"}'
```
Request:
```json
{"amount": 3000, "currency": "GEL", "reason": "one item returned"}
```
Response 200:
```json
{"refund_id": "rf_…", "status": "done", "record": "eyJ…", "simulated": false}
```
Response 202:
```json
{"refund_id": "rf_…", "status": "pending", "simulated": false}
```
Response 502:
```json
{"error": {"code": "refund_failed", "rule": null, "message": "Flitt reported that the reversal failed; nothing was refunded",
           "fix": "Flitt reported that the reversal failed; nothing was refunded; tell the operator",
           "retryable": false, "side_effects": "none", "request_id": "…", "doc": "CONTRACTS.md#err-refund_failed"},
 "refund_id": "rf_…", "record": "eyJ…", "simulated": false}
```
A failed refund does not block the next one; send a new refund with a new `Idempotency-Key`.

### 6.4 `POST /shop/v1/tokens/void`

Gives back a token the shop will not charge (the same transition as the agent's release). No `Idempotency-Key`.

Body: `{"token"}`, required.

| Status | When | Body |
|---|---|---|
| 200 | the token is released (or already was) | `{"token_state": "released"}` |
| 409 `token_not_releasable` | the token is `redeemed` or `expired` | error body plus `token_state` |
| 404 `not_found` | the layer does not know the token, or it belongs to another shop | error body |
| 401 `shop_key_invalid` | | error body |
| 422 `request_invalid` | `token` missing or longer than 200 characters | error body |

A token past its expiry is swept first, so it answers 409 with `token_state: "expired"`.

```
curl -sS -X POST "$LAYER/shop/v1/tokens/void" -H "Authorization: Bearer $SHOP_KEY" -H "Content-Type: application/json" -d '{"token":"ap2t_…"}'
```
Request:
```json
{"token": "ap2t_…"}
```
Response 200:
```json
{"token_state": "released"}
```

## 7. What the shop must do with each answer

For the team's mock shop (`wallet` payment method). Call the charge outside the store lock, with `amount` = the order total in minor units (the mock shop keeps decimal GEL: multiply by 100) and `shop_order_ref` = the order id.

| Layer answer to `POST /shop/v1/charges` | Shop result | Order state |
|---|---|---|
| 200 (`status: "charged"`) | `success` | `processing` |
| 202, a timeout (9 s), an unreadable body, or any error with `side_effects: "unknown"` (for example 409 `charge_in_progress`, 500 `internal_error`) | deferred: never a failure | `on-hold` (the connector maps it to `deferred`); read `GET /shop/v1/payments/{payment_id}` until `charged` or `declined` |
| 402 `charge_declined` | `failure` with `decline_reason` | as for any `failure` today |
| an error with `side_effects: "none"` and `retryable: true` (`psp_unavailable`, `busy`) | send the same charge once more, then map that answer by this table; a second error is `failure` | as for any `failure` today |
| any other error | `failure` | as for any `failure` today |

- Refunds: a new refund endpoint in the mock shop calls `POST /shop/v1/payments/{id}/refunds`.
- The existing `tok_declined` test path stays for the old flow.

## 8. What the gateway must provide

### 8.1 The checkout hash, passed to the shop

After `VerifyMandateAsync` succeeds, the verified closed checkout mandate's `checkout_hash` travels in the payment port input (new field `CheckoutHash`), and the mock-shop connector body gains `"checkout_hash": {{ input.checkoutHash | object.to_json }}` next to `token`. The mock shop's `PaymentRequest` gains `CheckoutHash`. The value is the same string as the closed payment mandate's `transaction_id`.

### 8.2 The profile with `keys[]`

- The layer fetches each shop's gateway profile from the registry's `gateway_profile_url` (`<gateway base URL>/.well-known/ucp`) and reads `keys[]`: the public P-256 JWKs that sign `merchant_authorization`.
- A key matches the checkout JWT's header `kid` by its `kid` member or, lacking one, by its RFC 7638 thumbprint.
- The layer caches `keys[]` for 60 seconds; an unknown `kid` forces one refresh. The fetch has a 2-second connect and a 3-second read timeout; failure gives the agent 503 `gateway_unreachable`.
- The profile URL must be reachable from the layer's container.
- The MCP transport needs no change: the checkout response keeps `ap2.merchant_authorization` as built today (a detached ES256 JWS over the JCS checkout without `ap2`, header `{"alg":"ES256","kid":<thumbprint>}`).
- The gateway's public host name is the shop id (section 9). Two gateways on one host with different ports would be one merchant, so each needs its own host name.

### 8.3 The wallet handler

| Item | Value |
|---|---|
| Name | `com.ucpintegration.payment.flitt_ap2` |
| Version | `2026-12-06` |
| Spec and schema documents | on HTTPS; their URLs are **not yet fixed** (open with the gateway's owner, issue [#19](https://github.com/dolmaza/ucp-integrator/issues/19)) |
| Instrument type | `card` |
| `credential.token` | opaque single-use string starting `ap2t_` |
| `expires_at` | RFC 3339; equals `token_expires_at` of the agent door |
| Handler config | `{"ap2_layer_url": <layer base URL>, "jwks_uri": <layer base URL>/.well-known/jwks.json}` |

## 9. The registry entry a shop needs

The layer reads its shop registry (TOML) at start from `SHOP_REGISTRY_PATH`. One entry per shop:

```toml
[[shop]]
id = "gateway-a.localhost"                      # shop id = AP2 merchant id = the gateway's public host name
name = "Shop A"                                 # shown on the person's pages
website = "http://shop-a.localhost:5080"
gateway_url = "http://gateway-a.localhost:8080" # how the layer reaches the gateway inside compose
gateway_profile_url = "http://gateway-a.localhost:8080/.well-known/ucp"
shop_key_sha256 = "<64 hex characters>"         # SHA-256 hex of the raw shop key
```

- `id` must be the host of the gateway's `Ucp__PublicBaseUrl` or storefront URL, so the gateway's own host match also passes. The agent uses it as `payee.id`, and `shop_ids` in a proposal lists these ids.
- The real ids and URLs (`gateway-a.localhost` above, `config/shops.toml`) are placeholders: **not yet fixed** until the team names the compose services; open with the gateway's owner in issue [#19](https://github.com/dolmaza/ucp-integrator/issues/19).
- Development registry (`shops.dev.toml`): ids `mock-gateway-a.localhost` and `mock-gateway-b.localhost` (the mock client's stand-in gateway, port 8091). Their shop keys are development-only values: raw `dev-shop-a-key-not-a-secret` (SHA-256 `c4def98bbf291102c40130938a9bc5a9a94515502f8e3efa2fa7270a6c532093`) and raw `dev-shop-b-key-not-a-secret` (SHA-256 `6392095cead4f454457241de94b83ecceaefd036f10e56f6d1084bce4cc1bec3`). Their names are `Shop A` and `Shop B`; `website`, `gateway_url` are `http://<id>:8091` and `gateway_profile_url` is `http://<id>:8091/.well-known/ucp`.
- To make a shop key: `python -c "import secrets;print(secrets.token_urlsafe(48))"`; put the raw key in the shop's env and its SHA-256 hex in the registry. The layer refuses to start when `shop_key_sha256` is not 64 hex characters.

## 10. Receipts, refund records and keys

### 10.1 Keys: `GET /.well-known/jwks.json`

Unsigned. `{"keys": [ … ]}` (RFC 7517) with the two public keys. Each has `kty`, `crv`, `x`, `y`, `kid` (RFC 7638 thumbprint), `use: "sig"`, `alg: "ES256"` and our member `ap2_role`: `"consent"` or `"receipt"`.

```json
{"keys": [
  {"kty": "EC", "crv": "P-256", "x": "…", "y": "…", "kid": "…", "use": "sig", "alg": "ES256", "ap2_role": "consent"},
  {"kty": "EC", "crv": "P-256", "x": "…", "y": "…", "kid": "…", "use": "sig", "alg": "ES256", "ap2_role": "receipt"}
]}
```

Verify a receipt or refund record under the key with `ap2_role: "receipt"` whose `kid` equals the JWS header `kid`. A receipt never verifies under the consent key.

### 10.2 Payment receipt

A compact JWS, header `{"alg": "ES256", "kid": <receipt kid>, "typ": "JWT"}`. Returned in the 200 of a charge, in `GET /shop/v1/payments/{id}` and in `payment.receipt` of `GET /agent/v1/payment-requests/{id}`.

| Claim | Type | Meaning |
|---|---|---|
| `status` | `"Success"` or `"Error"` | |
| `iss` | string | the layer's `AP2_ISSUER` (the proposal's `issuer`) |
| `iat` | integer seconds | |
| `reference` | string | base64url SHA-256 of the final token of the payment chain as presented (`jwt~disclosures~`, like `sd_hash`): the closing hop; on the approval path, the consent-signed approval mandate |
| `payment_id` | string | the layer's payment id |
| `psp_confirmation_id` | string | Flitt's `payment_id` |
| `network_confirmation_id` | string | Flitt's `rrn` |
| `error`, `error_description` | string | only when `status` is `Error` |
| `jti` | string | our extension: the payment id |
| `transaction_id`, `amount`, `currency`, `payee_id`, `simulated` | | our extensions |

**Error receipt** (in the 403 deny of `POST /agent/v1/payment-requests`, except at rows 1 and 2 and except `card_not_saved`): `status: "Error"`, `iss`, `iat`, `error`, `error_description`, `reference` (left out when no token could be parsed), and `payment_id` = the payment request id. No extension claims.

### 10.3 Refund record

Our extension, same header and key. Claims: `iss`, `iat`, `jti` (refund id), `type: "refund"`, `payment_id`, `reference` (the payment receipt's), `amount`, `currency`, `status` (`"Success"` or `"Error"`), `simulated`. A record is issued only when a refund is final: `Success` when it is `done` (returned in the 200), `Error` when it is `failed` (returned in the 502 `refund_failed`). A pending or unknown refund has no record, and a `Pending` record is never issued.

### 10.4 Payment token

- `ap2t_` + `secrets.token_urlsafe(32)`. Opaque, not a JWT. Single use. Lives 10 minutes.
- Bound to one checkout hash, one shop, one amount and currency, and to the card saved when it was issued. If that card is no longer saved at charge time, the charge answers 402 with `decline_reason: "card_replaced"`.
- The agent puts it in `payment.instruments[0].credential.token`; the shop redeems it at `POST /shop/v1/charges`.
- Never log a token; show at most its first 8 characters.

## 11. Other doors

- `POST /flitt/callback`: Flitt only. The layer stores the body, checks Flitt's signature, answers 200, and then reads the order status from Flitt; it acts on the status answer, never on the callback body. The answer is `{"received": true}`. A bad signature is stored, answered 200 and ignored. A body over 64 KiB answers 413 `request_invalid`, rule `body.size`, and is not processed; a body of 256 KiB or more gets the general 400 of section 2 first. When the callback names one of our payments that is `charging` or `needs_review`, the layer reads that order's status and settles the payment through the same finalize as the charge (one receipt, one ledger move); the callback's own fields are never used. On the hackathon network no Flitt server callback arrived, so status reads decide every outcome there.
- `GET /healthz`: anyone. Fields `db`, `keys`, `registry`, `card_saved`, `flitt_card_mode`, `flitt_charge_mode`, `flitt_refund_mode`, `callback_base_url_set`, `reconciler_last_run`, `reconciler_ok`, `callbacks_bad_signature`, `flitt_last_error`. 503 when any of `db`, `keys`, `registry` or `reconciler_ok` is false; else 200.
- `GET /docs` and `GET /openapi.json`: the generated API description (not reachable through the Flitt tunnel).

## 12. One value, many names

### 12.1 Names across doors

| Value | Agent door / mandates | Shop door | Gateway / UCP | Receipt |
|---|---|---|---|---|
| hash of the checkout JWT | `transaction_id` (closed payment content, hop `nonce`) | `checkout_hash` (charge body) | closed checkout content `checkout_hash`; `CheckoutHash` / `input.checkoutHash` to the shop | `transaction_id` |
| payment token | `token` (201, GET) | `token` (charge, void body) | `payment.instruments[0].credential.token` | — |
| token expiry | `token_expires_at` | — | wallet handler `expires_at` | — |
| giving a token back | `POST …/payment-requests/{id}/release` | `POST /shop/v1/tokens/void` | — | — (same transition: token `issued` → `released`) |
| shop id | `shop_ids[]` (proposal), `payee.id` (closed payment), `shops[].id` | the shop key's registry entry | the gateway's public host name | `payee_id` |
| the layer's issuer | `issuer` (proposal answers), hop `aud` of the payment chain | — | — | `iss` |
| amount | `payment_amount.amount` (minor units) | `amount` (minor units) | checkout `totals[type=total]` (minor units); mock shop order total (decimal GEL ×100) | `amount` |
| payment id | `payment.payment_id` (GET payment request) | `payment_id` | — | `payment_id`, `jti` |
| payment request id | `payment_request_id` | — | — | error receipt `payment_id` |
| agent key id | `keyid` (signature), `cnf.jwk` thumbprint | — | agent profile `keys[].kid` | — |
| card | `instrument` (proposal), `payment_instrument` (closed payment) | — | `payment.instruments[0].type` = `card` | — |
| shop order | — | `shop_order_ref` | the mock shop's order id | — |
| Flitt ids | — | — | — | `psp_confirmation_id` (Flitt `payment_id`), `network_confirmation_id` (Flitt `rrn`) |

### 12.2 Status words across doors

One purchase, read across the doors. The page word is what the person sees and what the mock client prints.

| Payment request `status` (agent) | `token_state` | Payment `status` (shop) | Shop HTTP | Receipt `status` | Page word |
|---|---|---|---|---|---|
| `denied` | — | — | — | `Error` (error receipt) | Blocked |
| `pending_approval` | — | — | — | — | Waiting for your approval |
| `refused` | — | — | — | — | Refused by you |
| `allowed` | `issued` | — | — | — | Allowed, not yet paid |
| `approved` | `issued` | — | — | — | Approved, not yet paid |
| `allowed` / `approved` | `released` or `expired` | — | — | — | Expired unused |
| `allowed` / `approved` | `redeemed` | `charging` or `needs_review` | 202 | — | Being confirmed |
| `allowed` / `approved` | `redeemed` | `charged`, `refunded` 0 | 200 | `Success` | Paid |
| `allowed` / `approved` | `redeemed` | `charged`, `refunded` > 0 | 200 | `Success` | Partly refunded |
| `allowed` / `approved` | `redeemed` | `refunded` | 200 | `Success` | Refunded |
| `allowed` / `approved` | `redeemed` | `declined` | 402 (or 502 `psp_error` / `psp_unavailable`) | — | Declined by the bank |

Refunds:

| Refund `status` | Refund HTTP | Refund record `status` | Effect on the payment |
|---|---|---|---|
| `done` | 200 | `Success` | `refunded` grows; payment becomes `refunded` when fully refunded |
| `pending` | 202 | — | none yet |
| `unknown` | 202 | — | none yet |
| `failed` | 502 `refund_failed` | `Error` | none |

## 13. Error codes

One row per code. `fix` is copied from the layer's code table (`flitt_ap2_layer/api/error_codes.py`); `<PUBLIC_BASE_URL>` is replaced by the layer's public base URL in the answer. An error raised before any charge call has `side_effects: "none"`.

| Code | HTTP | Meaning | `fix` (exact text) | `retryable` | `side_effects` | `retry_after_seconds` |
|---|---|---|---|---|---|---|
| <a id="err-digest_mismatch"></a>`digest_mismatch` | 400 | Agent door. `Content-Digest` does not match the raw body bytes (checked first). | Compute Content-Digest over the exact body bytes you send, sign again and resend | `false` | `none` | — |
| <a id="err-signature_missing"></a>`signature_missing` | 401 | Agent door. No `Signature` / `Signature-Input` headers. | Sign the request with RFC 9421 using your agent key and send it again | `false` | `none` | — |
| <a id="err-signature_invalid"></a>`signature_invalid` | 401 | Agent door. The signature does not verify, does not cover a required component (rule `signature.components` when `content-digest` or `idempotency-key` is sent but not covered), carries two `Signature` labels (rule `signature.multiple`), or `created` is more than 300 s old or more than 60 s in the future (rule `signature.created`; the message gives the server's time and the allowed age). | Sign again with a fresh created time, covering every required component, with a single Signature label | `false` | `none` | — |
| <a id="err-key_not_found"></a>`key_not_found` | 401 | Agent door. `keyid` is not an agent key the layer knows (keys become known through `POST /agent/v1/limits/proposals`). | No limits are on record for this agent key; propose limits again | `false` | `none` | — |
| <a id="err-request_invalid"></a>`request_invalid` | 422; 400 or 413 for `body.size` | Any JSON door. The body does not have the documented shape; `rule` is the field path. A body over 256 KiB answers **400** with rule `body.size`; a Flitt callback over 64 KiB answers **413** with rule `body.size`. | Correct the field named in rule and send it again with a new Idempotency-Key | `false` | `none` | — |
| <a id="err-idempotency_key_missing"></a>`idempotency_key_missing` | 422 | Agent-door POST or shop-door refund without an `Idempotency-Key` header. | Add an Idempotency-Key header holding a new UUID and send the request again | `false` | `none` | — |
| <a id="err-idempotency_key_reused"></a>`idempotency_key_reused` | 422 | The same `Idempotency-Key` was used before with a different body (or path). | This key was used for a different request; send it again with a new Idempotency-Key | `false` | `none` | — |
| <a id="err-limits_invalid"></a>`limits_invalid` | 400 | Agent door, proposal. A limit is out of range; `rule` is the field: `agent_jwk` (a private member was sent, or not an EC P-256 key), `currency` (not `GEL`), `amount_min` (greater than `amount_max`), `amount_max`, `budget_max` (not a JSON integer from 1 to 10^12), `shop_ids` (empty or unknown id), `line_items` (on a `general` proposal, or an entry without an id, a quantity of 1 or more, or acceptable items), `valid_days` (not an integer from 1 to 30), `note` (over 200 characters). | Correct the limit named in rule and propose again with a new Idempotency-Key | `false` | `none` | — |
| <a id="err-not_found"></a>`not_found` | 404 | Any JSON door. Unknown path or id, or a record that belongs to another agent key or another shop (also a void of an unknown token or of another shop's token). | Check the path and the id; only your own records can be read | `false` | `none` | — |
| <a id="err-method_not_allowed"></a>`method_not_allowed` | 405 | Any JSON door. The path exists but not with this method. | Use the method CONTRACTS.md gives for this path | `false` | `none` | — |
| <a id="err-mandate_invalid_signature"></a>`mandate_invalid_signature` | 403 | Agent door, payment request. The chain is malformed or a signature fails: rows 1 and 2 (no receipt; rules such as `chain.size`, `chain.tokens`, `chain.key_binding`, `chain.unclosed`, `token.format`, `token.alg`, `token.header`, `token.disclosures`, `token.delegate_payload`, `mandate.disclosures` for more than 64 disclosures, `root.typ`, `root.signature`), the key tie (rule `agent.key_mismatch`) or the closing hop (rules `hop.typ`, `hop.signature`, `hop.sd_hash`, `hop.aud`, `hop.nonce`, `cnf`). | Close the mandate again with the agent key the limits name and send it again with a new Idempotency-Key | `false` | `none` | — |
| <a id="err-agent_missing_key"></a>`agent_missing_key` | 403 | Agent door, payment request. The root token's `kid` is not the layer's consent key (rule `root.kid`). | Use the open mandates this layer issued for your limits; propose limits again | `false` | `none` | — |
| <a id="err-mandate_expired"></a>`mandate_expired` | 403 | Agent door, payment request. `exp` or `iat` of a token is outside the 5-minute skew (rules `time.exp`, `time.iat`). | Close the mandate again and send a new request with a new Idempotency-Key | `false` | `none` | — |
| <a id="err-mandate_scope_mismatch"></a>`mandate_scope_mismatch` | 403 | Agent door, payment request. The purchase is outside the mandates; `rule` names which: `mandate.unknown`, `vct`, `claim.<name>`, `content`, `payee.unregistered`, `transaction_id`, `payment_amount`, `checkout.allowed_merchants`, `checkout.line_items`, `payment.allowed_payees`, `payment.reference`, `payment_instrument` (the card was replaced: read the proposal again), or a constraint type the layer does not know. | The purchase is outside your limits (see rule); change the purchase or propose new limits, then send it again with a new Idempotency-Key | `false` | `none` | — |
| <a id="err-merchant_authorization_invalid"></a>`merchant_authorization_invalid` | 403 | Agent door, payment request. The checkout JWT does not verify under the shop's gateway profile `keys[]` (rules `checkout.kid`, `checkout.signature`, `token.format`, `token.alg`, `token.header`). | Fetch the checkout from the shop again, unchanged, and send it again with a new Idempotency-Key | `false` | `none` | — |
| <a id="err-transaction_replayed"></a>`transaction_replayed` | 403 | Agent door, payment request. This checkout hash already has a live payment request. The body carries `live_payment_request_id` when that request is the same agent key's. | This checkout already has a live payment request; read it with GET /agent/v1/payment-requests/{live_payment_request_id} | `false` | `none` | — |
| <a id="err-card_not_saved"></a>`card_not_saved` | 409 | Agent door, payment request. No card is saved. No record is written, so the same `Idempotency-Key` works once a card is saved. | A person must save a card at &lt;PUBLIC_BASE_URL&gt;/card; then send the request again | `false` | `none` | — |
| <a id="err-gateway_unreachable"></a>`gateway_unreachable` | 503 | Agent door, payment request. The shop's gateway profile could not be fetched (2 s connect, 3 s read); the message names the profile address. Not stored, so the same request may be sent again. | The shop's gateway profile could not be fetched; nothing was changed; send the same request again later | `true` | `none` | — |
| <a id="err-token_not_releasable"></a>`token_not_releasable` | 409 | Agent release or shop void of a token that is already redeemed or expired; the body carries `token_state` (`redeemed` or `expired`) at the top level. | The token was already redeemed or has expired; nothing is left to release | `false` | `none` | — |
| <a id="err-busy"></a>`busy` | 503 | Any JSON door. The database stayed locked; header `Retry-After: 1`. | Nothing was changed; send the same request again after retry_after_seconds | `true` | `none` | 1 |
| <a id="err-shop_key_invalid"></a>`shop_key_invalid` | 401 | Shop door. Missing or wrong `Authorization: Bearer` shop key. | Send Authorization: Bearer with the shop key registered for your shop | `false` | `none` | — |
| <a id="err-token_unknown"></a>`token_unknown` | 404 | Shop door, charge. No such token. | Ask the agent for the token again; this one is not known to the layer | `false` | `none` | — |
| <a id="err-token_expired"></a>`token_expired` | 410 | Shop door, charge. The token is past its 10 minutes. | The token lived 10 minutes; the agent must request a new payment | `false` | `none` | — |
| <a id="err-token_released"></a>`token_released` | 409 | Shop door, charge. The token was released by the agent or voided by the shop. | The agent released this token; the agent must request a new payment | `false` | `none` | — |
| <a id="err-checkout_mismatch"></a>`checkout_mismatch` | 409 | Shop door, charge. `checkout_hash` differs from the one the token was issued for. | Send the checkout_hash of the checkout the token was issued for | `false` | `none` | — |
| <a id="err-amount_mismatch"></a>`amount_mismatch` | 409 | Shop door, charge. `amount` or `currency` differs from the token's; the message gives both numbers and the unit. | Send the amount and currency the token was issued for, in minor units | `false` | `none` | — |
| <a id="err-charge_in_progress"></a>`charge_in_progress` | 409 | Shop door, charge. The first charge with this token is still running; header `Retry-After: 2`; the body carries `payment_id`. Keep the order on hold. | The first charge with this token is still running; read GET /shop/v1/payments/{payment_id} or send the same charge again after retry_after_seconds; keep the order on hold, never mark it failed | `true` | `unknown` | 2 |
| <a id="err-token_wrong_shop"></a>`token_wrong_shop` | 403 | Shop door, charge. The token was issued for another shop. | This token was issued for another shop; it cannot be charged here | `false` | `none` | — |
| <a id="err-charge_declined"></a>`charge_declined` | 402 | Shop door, charge. Flitt declined, the demo decline switch was armed, or the card was replaced (`decline_reason` `card_replaced`). The body carries `payment_id`, `decline_reason`, `simulated`. | The payment was declined (see decline_reason); the agent must request a new payment | `false` | `none` | — |
| <a id="err-psp_error"></a>`psp_error` | 502 | Shop door, charge. Flitt rejected the request itself; the body carries `psp_code`. The payment is declined with reason `psp_rejected:<code>`. | Flitt refused the request (see psp_code); nothing was charged; tell the operator | `false` | `none` | — |
| <a id="err-psp_unavailable"></a>`psp_unavailable` | 502 | Shop door, charge. The connection to Flitt was refused before anything was sent. The payment is declined with reason `psp_unavailable` and its budget released. | Flitt could not be reached and nothing was charged; the agent must request a new payment | `true` | `none` | — |
| <a id="err-not_refundable"></a>`not_refundable` | 409 | Shop door, refund. The payment is not charged (rule `state`), the amount is more than what remains unrefunded (rule `amount`), or the currency is not the payment's (rule `currency`). | Read GET /shop/v1/payments/{payment_id}; refund at most the amount not refunded | `false` | `none` | — |
| <a id="err-refund_in_progress"></a>`refund_in_progress` | 409 | Shop door, refund. Another refund of this payment is not final yet; header `Retry-After: 2`. | Another refund of this payment is not final; read GET /shop/v1/payments/{payment_id} and try again after retry_after_seconds | `true` | `none` | 2 |
| <a id="err-refund_failed"></a>`refund_failed` | 502 | Shop door, refund. Flitt reported that the reversal failed, refused the request, or could not be reached on any of three tries. The body carries `refund_id`, `record` (a refund record with `status: "Error"`) and `simulated`. | Flitt reported that the reversal failed; nothing was refunded; tell the operator | `false` | `none` | — |
| <a id="err-internal_error"></a>`internal_error` | 500 | Any JSON door. An unexpected error; the outcome of the call is not known. | Read the record's status (GET on the payment request or payment) before any retry, and report the request_id | `false` | `unknown` | — |

## 14. Format points the agent and the gateway must match

These points fix the mandate format where the specifications (AP2 v0.2, UCP 2026-08-25, RFC 9901) leave room or where earlier drafts of this plan were wrong.

1. **Merchant match.** `checkout.allowed_merchants` matches when the shop id equals an `allowed[].id`; where ids are absent, when `name` and `website` are both equal. Matching on `id` is our choice; AP2 says only that the merchant must be in `allowed`. The shop id is the gateway's public host name, so the gateway's own host match (the team's recorded choice, ADR-0013) also passes. That host match is not a request to the gateway owners.
2. **Receipt `reference`** is the hash of the final token of the payment chain as presented (`jwt~disclosures~`), computed like `sd_hash`.
3. **Error receipts** come with denies from the check "the open mandate is one the layer issued" on; malformed chains and wrong root keys get none, and neither does `card_not_saved`.
4. **Selective disclosure.** Each `allowed[]` entry and each `acceptable_items[]` entry of an open mandate is its own array-element disclosure. The agent may leave out entries it does not need; an undisclosed entry counts as absent. `payment.reference.conditional_transaction_id` is the hash of the open checkout mandate as the layer issued it, with all its disclosures.
5. **Closed payment `vct`** is `mandate.payment.1`.
6. **`acceptable_items[]` entries** carry `id` and `title`.
7. **Closing hop `typ`** is `kb+sd-jwt` (`kb-sd-jwt` is also accepted on input). Chains have one token (the layer's approval mandate) or two (open plus closed); no intermediate hop is ever emitted.
8. **Root header** is `{"alg":"ES256","typ":"dc+sd-jwt","kid":<consent kid>}`. AP2 v0.2 defines no root `typ`; `dc+sd-jwt` is our choice. Roots carry no `iss`.
9. **Payment token in `credential.token`** (see section 15).
10. **No `alg` parameter** in `Signature-Input` when the agent's key also signs UCP requests.
11. **No trailing Key Binding JWT** after a `kb+sd-jwt` closing hop. On a one-token chain the layer's verifier refuses one too (rule `chain.key_binding`); that is a limit of this verifier, not a claim about the specification.

## 15. Deliberate differences from the specifications

- **A single-use layer token in `credential.token`.** UCP places the payment mandate itself in `payment.instruments[0].credential.token`. This design places the layer's single-use token (`ap2t_…`) there; the payment mandate goes to the layer on the agent door, and the shop redeems the token on the shop door.
- **Amounts are integers in minor units** in mandates, receipts and every door. AP2's examples use decimal amounts; Flitt takes minor units.
- **Our own error body** (section 2.1), not RFC 9457.
- **Extensions where a specification is silent** (marked as ours): the root `typ` `dc+sd-jwt`; the merchant match on `id`; `conditional_transaction_id` over the full open checkout presentation; the receipt claims `jti`, `transaction_id`, `amount`, `currency`, `payee_id`, `simulated`; the refund record as a whole; the `ap2_role` member in the JWKS; `budget_max`, `valid_days` and `note` on proposals.
- **Stricter than the .NET verifier, as RFC 9901 says:** a disclosure digest that appears twice anywhere in a token is refused, and every hop must carry `aud` and `nonce`.

## 16. Requests already filed with the gateway owners

Filed on `dolmaza/ucp-integrator`, checked against the code at commit `2983a67` and the specifications:

- [#9](https://github.com/dolmaza/ucp-integrator/issues/9): the mandate verifier accepts hops without `aud` and `nonce`, and a trailing Key Binding JWT keyed from a `cnf` outside the delegate payload (`CheckoutMandateVerifier.cs` L24-27, L117, L127, L132-139, L237-256; RFC 9901 §4.3 and the delegated SD-JWT draft §5.1.4 and §6).
- [#10](https://github.com/dolmaza/ucp-integrator/issues/10): request signatures without `created` are refused, though UCP makes `created` optional (`RequestSignatureVerifier.cs` L153-157, ADR-0012 line 10; UCP signatures, Replay Protection).
- [#11](https://github.com/dolmaza/ucp-integrator/issues/11): no AP2 Checkout Receipt is returned after a checkout mandate is checked (`Ap2Errors.cs` L4-12; AP2 specification, Checkout Mandate and Verification: Merchant).

Work the layer needs from the gateway and the shop (sections 7, 8 and 9):

- [#17](https://github.com/dolmaza/ucp-integrator/issues/17): the gateway passes the verified `checkout_hash` to the shop on wallet payments (section 8.1).
- [#18](https://github.com/dolmaza/ucp-integrator/issues/18): the mock shop charges wallet payments through the layer (section 7).
- [#19](https://github.com/dolmaza/ucp-integrator/issues/19): a second gateway and shop pair, each with its own host name, and the wallet handler entry (sections 8.3 and 9). The `handler_id`, the handler's spec and schema URLs and the real registry entries are open there.
