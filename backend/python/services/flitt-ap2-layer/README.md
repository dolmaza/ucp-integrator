# Flitt AP2 layer

The service between a shopping agent, the shops' UCP gateways and Flitt: it issues spending limits as AP2 mandates, checks each payment against them, and charges the saved card through Flitt.

## What it does, in short

A person lets a shopping agent buy things for them, inside limits they set once. This service is the "bank side" of that:

- it keeps the person's card (saved at Flitt; the service never sees the card number);
- it shows the person a page where they allow the limits, and another where they approve a purchase that breaks a limit;
- for each purchase it checks the agent's signed request against the limits and the budget across all shops;
- if the purchase is fine it gives the agent a **payment token**: one use, 10 minutes, tied to one shop, one checkout and one amount;
- when the shop presents that token, it charges the card through Flitt and returns a signed receipt.

No AI model runs here. It only checks signatures and numbers.

What the person sees is in [`docs/pages.md`](docs/pages.md), with a screenshot of each page.

It has two clients: **the shopping agent** and **the UCP side** (each shop's gateway and shop server). The full reference for both, with every field, example and error code, is [`CONTRACTS.md`](CONTRACTS.md). The two sections below are the short version.

### One purchase, start to end

```
person            agent                 gateway + shop (UCP)          this service            Flitt
  |  "buy tea"      |                          |                           |                    |
  |                 |-- create checkout ------>|                           |                    |
  |                 |<-- signed checkout ------|                           |                    |
  |                 |-- may I pay this? (signed request) ----------------->|  checks limits     |
  |                 |<-- payment token ------------------------------------|                    |
  |                 |-- complete checkout, with the token ->|              |                    |
  |                 |                          |-- charge this token ----->|-- charge card ---->|
  |                 |                          |<-- paid, signed receipt --|<-- approved -------|
  |                 |<-- order confirmed ------|                           |                    |
```

The person appears only three times: to save a card, to allow the limits, and to approve a purchase that is over a limit.

## Client 1: the shopping agent

The agent calls the **agent door**, `/agent/v1`. Every request is signed with the agent's own key (HTTP message signatures, RFC 9421), so the service knows which agent is asking. The Python package `ap2-mandates` (`backend/python/packages/ap2-mandates`, import `ap2_mandates`) does the signing and builds the mandates; the agent does not write that code itself.

**Once, before shopping**

1. Make a key: `ap2_mandates.keys.generate_es256()`. Keep it.
2. Ask for limits: `POST /agent/v1/limits/proposals` with the agent's public key, the shops, the most it may spend per purchase, and the total budget.
3. Show the person the `confirm_url` from the answer. They open it, sign in, and press "Allow these limits".
4. Poll `GET /agent/v1/limits/proposals/{id}` every 2 seconds. When it says confirmed, keep what it returns: two **open mandates** (signed proof of the limits) and the card to name in payments.

**For each purchase**

1. Create the checkout at the shop's gateway (UCP), as usual.
2. Turn the gateway's signature and the checkout into one string, then sign two **closed mandates** for exactly this purchase: one for the gateway, one for this service.
   - `ap2_mandates.checkout_jwt.attach(checkout, merchant_authorization)`
   - `ap2_mandates.mandates.close_checkout(...)` (for the gateway)
   - `ap2_mandates.mandates.close_payment(...)` (for this service)
3. Ask to pay: `POST /agent/v1/payment-requests` with the payment mandate and the signed checkout. Three answers are possible:
   - **201**: inside the limits. The answer holds the payment token.
   - **202**: over a limit. Show the person the approval link, then poll `GET /agent/v1/payment-requests/{id}`; the token appears there once they press Approve.
   - **403**: refused. The body says which rule failed and what to do next (`fix`).
4. Complete the checkout at the gateway, with the checkout mandate and the token in `payment.instruments[0].credential.token`.
5. If the gateway refuses the complete, call `POST /agent/v1/payment-requests/{id}/release`, so the reserved budget is freed.

Also: `GET /agent/v1/shops` lists the shops the service knows, with the ids to use in a proposal.

A working example of all of this is the mock agent in `backend/python/services/mock-client`.

## Client 2: the UCP side (gateway and shop)

Each shop has a UCP gateway in front of it and a shop server behind it. They use this service in different ways.

**The gateway** does not call this service at all. It needs three things:

1. **Keep signing checkouts as it does today.** This service reads the gateway's public signing keys from `<gateway>/.well-known/ucp` (`keys[]`) and uses them to check that a checkout the agent shows is real.
2. **Accept the payment token** as a wallet credential in `complete_checkout` (`payment.instruments[0].credential.token`, a string that starts with `ap2t_`) and hand it to the shop.
3. **Hand the shop the checkout hash** next to the token. It is the `checkout_hash` of the checkout mandate the gateway has just verified. The shop needs it to charge.

**The shop server** calls the **shop door**, `/shop/v1`, with its own secret key in the header `Authorization: Bearer <shop key>`:

| Call | When | What comes back |
|---|---|---|
| `POST /shop/v1/charges` with the token, the checkout hash and the amount | to take payment for an order | paid, with a signed receipt; or declined; or "not known yet" |
| `GET /shop/v1/payments/{payment_id}` | to read a payment, for example after "not known yet" | its current status, and any refunds |
| `POST /shop/v1/payments/{payment_id}/refunds` | to give money back, in full or in part | done, pending, or failed |
| `POST /shop/v1/tokens/void` | the order was cancelled before charging | the token is dead and the person's budget is freed |

**The one rule for the shop: only HTTP 200 means the money was taken.**

| Answer to a charge | What the shop does with the order |
|---|---|
| 200 | paid |
| 402 | declined: the order fails |
| 202, a timeout, or an error that says `"side_effects": "unknown"` | on hold: not a failure. Read `GET /shop/v1/payments/{payment_id}` until it says charged or declined |
| an error that says `"side_effects": "none"` and `"retryable": true` | send the same charge once more |
| any other error | the order fails; nothing was charged |

Sending the same token twice is safe: the second call returns the first payment and charges nothing.

**To add a shop**, give it one entry in the registry file (see "Shop registry" below): its id (the gateway's public host name), its gateway address, and the SHA-256 of its shop key.

## Where things stand

| Part | State on this branch |
|---|---|
| `ap2-mandates` package (keys, mandates, verifier, request signing, receipts) | built and tested |
| Card saving, sign-in, home and audit pages | built and tested |
| Flitt: card save, charge, refund | proven on Flitt's test merchant on 6 December 2026 (`docs/flitt-proof.md`) |
| Agent door: shops and limits (propose, confirm) | built and tested |
| Agent door: payment requests (check, token, release) | built and tested |
| Approval page for a purchase over the limits | built and tested |
| Shop door: charge, payment status, signed receipt | built and tested |
| Shop door: refund | built and tested |
| Shop door: void | built and tested |
| Reconciler (expiry of tokens, approvals, proposals; settling unclear charges and refunds) | built and tested |
| Mock client (stand-in gateway, mock agent, mock shop) | built; all eight scenarios pass in process and in Docker |
| Demo reset (`python -m flitt_ap2_layer.reset`) | built and tested |

## Quickstart (offline profile, Docker)

The offline profile needs no Flitt account, no tunnel and no 3-D Secure: card, charge and refund are simulated.

From the repository root:

```sh
(cd backend/python && uv run python tools/dev_init.py)
docker compose up -d --build ap2-layer
curl -s http://127.0.0.1:8090/healthz
curl -s http://127.0.0.1:8090/.well-known/jwks.json
```

- `tools/dev_init.py` writes `services/flitt-ap2-layer/.env` from `.env.example`: a random `SESSION_SECRET` and `DEMO_PASSWORD`, and the three Flitt modes set to `simulated`. It never overwrites a value already in `.env` and prints variable names only. The demo user is `demo`; its password is the `DEMO_PASSWORD` in that file.
- `/healthz` answers 200 when the database, the keys, the registry and the reconciler are fine, and 503 otherwise. Its body names the part that failed.
- The port is published on `127.0.0.1` only.
- Data lives in the compose volume `ap2data`: the SQLite database and the two signing keys (`keys/consent.jwk.json`, `keys/receipt.jwk.json`), created at first start. Keep the keys: new keys orphan every mandate signed so far.
- Stop with `docker compose stop ap2-layer`. To start from nothing, remove the container and then the volume with `docker volume rm ucp-integrator_ap2data` (this deletes the keys). Do not use `docker compose down -v`: it deletes every volume of the stack, the Postgres data included.

If a setting is wrong the container exits with status 2 and one line per problem in `docker compose logs ap2-layer`; no line shows a value.

### One purchase with the mock client (stage 1)

Hello world, no Docker, from `backend/python`: `uv sync --locked`, then `uv run pytest services/flitt-ap2-layer/tests/e2e/test_stage1_purchase.py -s` prints the numbered steps of one in-limit purchase (the real layer app and the real mock client, in one process).

Against the containers, from the repository root:

```sh
(cd backend/python && uv run python tools/dev_init.py)
docker compose --profile mock up --build -d
docker compose --profile mock exec mock-client python -m mock_client in-limit --auto-approve
```

- The `mock-client` service serves both stand-in shops on port 8091 under the aliases `mock-gateway-a.localhost` and `mock-gateway-b.localhost`, and runs the scenarios. `--auto-approve` signs in as the demo user and presses the buttons a person would.
- `up` without a service name starts the whole stack; `docker compose --profile mock up --build -d mock-client` starts only the layer and the mock client.
- Measured on 6 December 2026 (offline profile, Apple Silicon, Docker build cache partly warm): the three commands took 0.06 s, 57 s and 0.7 s; the scenario printed 10 steps and `Scenario in-limit: passed`.
- Stop with `docker compose --profile mock down` (never `-v`).

## Settings

Every setting, with its default, is in `.env.example`. The ones to know:

- `FLITT_CARD_MODE`, `FLITT_CHARGE_MODE`, `FLITT_REFUND_MODE`: `real` or `simulated`. The real modes use Flitt's public test merchant (`1549901` / `test`).
- `FLITT_CALLBACK_BASE_URL`: the URL of `cloudflared tunnel --url http://localhost:8090`. Empty means no callbacks; status reads then decide every outcome.
- `SHOP_REGISTRY_PATH`: the shop registry. The default, `/app/config/shops.dev.toml`, holds the mock client's two stand-in shops (development keys only). `config/shops.toml` is the example for real gateways. The `config` folder is mounted read-only into the container.

## Shop registry

Each `[[shop]]` entry has `id` (the AP2 merchant id: the gateway's host name), `name`, `website`, `gateway_url`, `gateway_profile_url` and `shop_key_sha256`, the SHA-256 hex of the shop's key. The raw key stays with the shop. The layer reads each gateway's signing keys from `gateway_profile_url` and keeps them for 60 seconds.

## Without Docker

From `services/flitt-ap2-layer`, after `tools/dev_init.py` (the service reads `.env` from the current folder; the two variables below override it):

```sh
DATA_DIR=./data SHOP_REGISTRY_PATH=config/shops.dev.toml \
  uv run uvicorn flitt_ap2_layer.main:app --port 8090
```
