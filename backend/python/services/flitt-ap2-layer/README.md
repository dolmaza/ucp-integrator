# Flitt AP2 layer

The service between a shopping agent, the shops' UCP gateways and Flitt: it issues spending limits as AP2 mandates, checks each payment against them, and charges the saved card through Flitt.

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
