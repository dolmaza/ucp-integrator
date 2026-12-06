# UCP Integrator

A single-tenant gateway that exposes one existing e-commerce store to AI shopping
agents through the **Universal Commerce Protocol** (UCP `2026-08-25`) with **AP2**
payment mandates. The store's platform stays the source of truth for catalog,
cart, prices, stock, orders and payment.

![The problem: every store speaks its own dialect](docs/images/readme-problem.png)

![The solution: one gateway for every platform](docs/images/readme-solution.png)

![How it works: one order, end to end](docs/images/readme-flow.png)

Demo video (2 min, Georgian): [`docs/demo-video/`](docs/demo-video/README.md)

- Plan: [`docs/PLAN.md`](docs/PLAN.md) · Decisions: [`docs/adr/`](docs/adr/)
- Rules: [backend](docs/backend/ARCHITECTURE.md) · [frontend](docs/frontend/ARCHITECTURE.md) constitutions
- How we work: [`docs/CONTRIBUTING.md`](docs/CONTRIBUTING.md)
- Connecting a store: [`docs/connectors/MAPPING.md`](docs/connectors/MAPPING.md) · onboarding a merchant:
  [`docs/runbooks/merchant-onboarding.md`](docs/runbooks/merchant-onboarding.md)
- Production: [VPS runbook](docs/runbooks/deploy-vps.md) · [release pipeline](docs/cicd/PIPELINE.md) ·
  [threat model](docs/security/threat-model.md) · [performance baseline](docs/performance/baseline.md)

## Repository layout

```
backend/ucp-integrator-api/   .NET 10 API (Clean Architecture: Domain, Application, Infrastructure, Api, BuildingBlocks)
backend/ucp-integrator-mock-shop/  reference store platform (REST, API key, payments, webhooks) for the connector
frontend/ucp-integrator-ui/   React 19 admin UI (en + ka)
deploy/                       local observability configs (OTel Collector, Tempo, Grafana); vps/: the production bundle
docs/                         plan, ADRs, constitutions
perf/                         k6 load tests (catalog, checkout)
docker-compose.yml            the whole system locally
```

## Run it

Prerequisite: Docker. Nothing else needs installing.

```bash
docker compose up -d --build                                # api + admin UI + mock shop
docker compose --profile observability up -d --build        # + OTel Collector, Tempo, Loki, Prometheus, Grafana
docker compose up -d --scale api=0 --scale worker=0 --scale frontend=0   # deps only (run api/worker/UI from the IDE)
docker compose logs -f api                                  # structured JSON logs
docker compose --profile observability down -v              # stop and reset all data
```

Visual Studio: set **docker-compose** as the startup project and press F5. The
debugger attaches to the API and Swagger opens.

| What | URL / port |
|---|---|
| Admin UI | http://localhost:5173 |
| Mock shop (API key `mock-shop-dev-key`, API under `/api/v1`) | http://localhost:5080 |
| Swagger UI (Development only) | http://localhost:8080/swagger |
| Liveness / readiness probes | http://localhost:8080/alive · http://localhost:8080/health |
| Worker probes (outbox relay, order webhooks, polling, purge) | http://localhost:8090/alive · http://localhost:8090/health |
| RabbitMQ management (`ucp` / `ucp`) | http://localhost:15672 |
| Postgres (`ucp` / `ucp`, db `ucp_integrator`) | localhost:5433 |
| Grafana: logs (Loki), traces (Tempo), metrics (`observability` profile, no login) | http://localhost:3000 |
| Prometheus (`observability` profile) | http://localhost:9090 |
| OTLP gRPC / HTTP (`observability` profile) | localhost:4317 / 4318 |

### Connect the mock shop

1. Sign in as `admin@local.dev` and open **Connector**.
2. Name it, keep the **Mock shop (Generic REST)** template, and create the first draft.
3. Under **Connection → Credentials**, store `mock-shop-api-key` with the value `mock-shop-dev-key`.
4. **Test all operations** (it places and cancels a real order in the mock shop), then **Publish**.

See [`docs/connectors/MAPPING.md`](docs/connectors/MAPPING.md) for mapping your own platform.

### Admin accounts

In Development the API seeds these accounts on start-up (password `Dev!Passw0rd` for all):

| Email | Role | Notes |
|---|---|---|
| `admin@local.dev` | Admin | |
| `integrator@local.dev` | Integrator | |
| `viewer@local.dev` | Viewer | |
| `firstrun@local.dev` | Admin | must change its password at first sign-in |

Swagger loop: `POST /admin/auth/login` → copy `accessToken` → **Authorize** → call
any secured endpoint. The refresh token never appears in a response body; it is an
HttpOnly cookie scoped to `/admin/auth`.

Outside Development nothing is seeded except one bootstrap Admin, created only while
no admin exists, which must change its password at first sign-in. Required settings:

| Setting | Purpose |
|---|---|
| `ConnectionStrings__Database` | Postgres connection string |
| `Jwt__SigningKeyPem` | ES256 private key (`openssl ecparam -name prime256v1 -genkey -noout \| openssl pkcs8 -topk8 -nocrypt`). Development falls back to an ephemeral key (sessions end on restart). |
| `Bootstrap__Admin__Email` / `Bootstrap__Admin__Password` | the first Admin (first run only) |
| `KeyVault__MasterKey` | base64 of 32 random bytes (`openssl rand -base64 32`) encrypting stored credentials |
| `Ucp__PublicBaseUrl` | the gateway's public https origin (profile, OAuth issuer, order links); start-up fails without it |
| `ReverseProxy__Enabled` + `ReverseProxy__KnownProxies__0` (or `KnownNetworks`) | behind a TLS proxy: trust `X-Forwarded-For`/`-Proto` from that proxy only |

Settings can also be files in `/run/secrets` named after the key (`Jwt__SigningKeyPem`), as Docker secrets are;
[`deploy/vps/`](deploy/vps/) sets all of this up.

## Develop without containers

```bash
# backend
cd backend/ucp-integrator-api
dotnet build && dotnet test                  # integration/E2E tests start Postgres via Testcontainers (Docker)
docker compose up -d postgres                # database for an IDE-run API
dotnet run --project src/Api                 # http://localhost:8080/swagger
docker compose up -d rabbitmq                # message bus for an IDE-run Worker
dotnet run --project src/Worker              # http://localhost:8090/health

# frontend
cd frontend/ucp-integrator-ui
npm ci
npm run dev                                  # http://localhost:5173
npm run typecheck && npm run lint && npm test && npm run e2e
npm run api:generate                         # regenerate Zod contract schemas from the running API's OpenAPI doc

# mock shop
cd backend/ucp-integrator-mock-shop
dotnet test && dotnet run --project src/MockShop   # http://localhost:5080
```

The UI keeps the access token in memory only; the refresh token is an HttpOnly cookie scoped to `/admin/auth`,
so a reload restores the session through `POST /admin/auth/refresh`. Point the UI at another API with
`VITE_API_URL` (and add that UI origin to the API's `Cors:AllowedOrigins`).
