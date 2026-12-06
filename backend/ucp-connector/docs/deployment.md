# Deployment, Configuration and Repository Map

This document covers environment configuration, hosted deployment, the smoke script, and the repository layout. See [README.md](../README.md) ([English](../README.en.md)) for the project overview.

## Environment variables

### Local gateway (`uv run --env-file .env gateway`)

| Variable | Required | Description |
| --- | --- | --- |
| `GATEWAY_PUBLIC_BASE_URL` | Yes | Public HTTPS base URL (`<url>/.well-known/ucp` is our agent identity at the integrator; keep it stable once approved) |
| `GATEWAY_MERCHANT_URL` | Yes | The UCP integrator's base URL; the gateway calls `<url>/ucp/v1/...` |
| `GATEWAY_ENCRYPTION_KEY` | Yes | 32 random bytes, base64url (`python3 -c "import os,base64;print(base64.urlsafe_b64encode(os.urandom(32)).decode())"`) |
| `GATEWAY_HOST` | No | Bind host (default `127.0.0.1`) |
| `GATEWAY_PORT` | No | Bind port (default `8787`) |
| `GATEWAY_DATA_DIR` | No | SQLite database directory (default `~/.local/share/ucp-gateway`) |
| `GATEWAY_SIGNING_KEY_PATH` | No | Agent signing key path, generated on first run (default `~/.local/share/ucp-gateway/agent-signing-key.pem`); keep outside the repo |

### Docker Compose (`compose.yaml`)

| Variable | Required | Description |
| --- | --- | --- |
| `PUBLIC_HOST` | Yes | Public hostname served by Caddy on ports 80/443 |
| `GATEWAY_ENCRYPTION_KEY` | Yes | 32 random bytes, base64url |
| `MERCHANT_URL` | Yes | The UCP integrator's base URL |

### On the integrator

- Approve our agent in the admin once it appears (unless the integrator's policy allows new agents automatically).
- Enable the wallet payment path and declare a wallet handler. The gateway pays with instruments for handler id `wallet`; an option is dropped as `no_wallet_payment` when the store's checkout doesn't list it.

## Hosted deployment on Azure

1. Provision an Ubuntu 24.04 VM with Docker, static DNS, and ports 80/443 open (SSH restricted to the deployer's IP):
   ```bash
   ./deploy/provision.sh
   ```
2. Deploy committed `HEAD`, generate `.env` on first run, build and start the Compose stack, and check `/.well-known/ucp`. Pass `MERCHANT_URL` to set or change the integrator:
   ```bash
   MERCHANT_URL=https://integrator.example ./deploy/push.sh
   ```

`compose.yaml` runs two services: **Caddy** (automatic HTTPS via `deploy/Caddyfile`) and the **gateway**.

Databases from schema v2 are migrated automatically on start-up: user accounts, connector tokens, addresses, cards, and sessions are preserved, while the removed tables (mandates, briefs, events, and old mock offers/purchases) are dropped. If an existing account already saved the decline test card (`4000 0000 0000 0002`), delete and re-add it so it receives the integrator's decline token.

## GitHub Actions

Pull requests to `main` run pytest and build the Docker image on a GitHub-hosted runner. A push to `main` repeats CI and deploys the tested SHA through Azure VM Run Command. Production deployments run one at a time. A superseded commit skips deployment.

The `ucp-github-deploy` managed identity trusts this repository’s immutable GitHub OIDC subject for `refs/heads/main`. The repository variables `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, and `AZURE_SUBSCRIPTION_ID` identify it. Its role assignment on the gateway VM grants VM read and Run Command. Because Run Command executes as root, write access to workflows on `main` is deployment access.

The VM downloads the public commit archive into `/opt/ucp-gateway/releases/<sha>`. Compose uses the existing `ucp-gateway` project, named volumes, and `/home/azureuser/ucp-gateway/.env`. The runner checks the public HTTPS profile after Compose returns. To roll back application code, revert the change on `main` and let CI deploy the revert.

## Verification

```bash
uv run pytest                                                   # Test suite, against an in-process fake integrator
uv run --env-file .env python scripts/live_smoke.py საფერავი  # Signed search → product → checkout → cancel against the integrator
```

## Repository structure

| Path | Contents |
| --- | --- |
| `src/gateway/` | Gateway modules: `config`, `db`, `signing`, `merchant`, `profile`, `vault`, `payments`, `checkout`, `firewall`, `shopping`, `mcp_server`, `web`, `app` |
| `src/gateway/templates/` | Server-rendered Georgian-first platform pages and `offer_app.html` (in-chat MCP App offer card) |
| `src/gateway/static/` | Platform stylesheet (`gateway.css`) |
| `tests/` | End-to-end MCP and platform tests, RFC 9421 signing vectors, and `fake_merchant.py`, a stand-in for the integrator |
| `scripts/` | `live_smoke.py` |
| `Dockerfile`, `compose.yaml` | Image build and hosted Compose stack (Caddy, gateway) |
| `.github/workflows/` | `ci-cd.yml` (pytest, Docker build, and Azure OIDC deployment on `main`) |
| `deploy/` | `Caddyfile`, `check-profile.sh`, `cloud-init.yaml`, `provision.sh`, `push.sh`, `run-command.sh` |
| `docs/spec/` | The original build specs, kept as history; the gateway has since been reduced to the flow in the README |
| `docs/demo/scenarios.md` | Demo script |
| `docs/security.md` | Security model and MCP tool reference |
