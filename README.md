# UCP Integrator

A single-tenant gateway that exposes one existing e-commerce store to AI shopping
agents through the **Universal Commerce Protocol** (UCP `2026-08-25`) with **AP2**
payment mandates. The store's platform stays the source of truth for catalog,
cart, prices, stock, orders and payment.

- Plan: [`docs/PLAN.md`](docs/PLAN.md) · Decisions: [`docs/adr/`](docs/adr/)
- Rules: [backend](docs/backend/ARCHITECTURE.md) · [frontend](docs/frontend/ARCHITECTURE.md) constitutions
- How we work: [`docs/CONTRIBUTING.md`](docs/CONTRIBUTING.md)

## Repository layout

```
backend/ucp-integrator-api/   .NET 10 API (Clean Architecture: Domain, Application, Infrastructure, Api, BuildingBlocks)
frontend/ucp-integrator-ui/   React 19 admin UI (en + ka)
deploy/                       local observability configs (OTel Collector, Tempo, Grafana)
docs/                         plan, ADRs, constitutions
docker-compose.yml            the whole system locally
```

## Run it

Prerequisite: Docker. Nothing else needs installing.

```bash
docker compose up -d --build                                # api + admin UI
docker compose --profile observability up -d --build        # + OTel Collector, Tempo, Loki, Prometheus, Grafana
docker compose up -d --scale api=0 --scale frontend=0       # deps only (run api/UI from the IDE)
docker compose logs -f api                                  # structured JSON logs
docker compose --profile observability down -v              # stop and reset all data
```

Visual Studio: set **docker-compose** as the startup project and press F5. The
debugger attaches to the API and Swagger opens.

| What | URL / port |
|---|---|
| Admin UI | http://localhost:5173 |
| Swagger UI (Development only) | http://localhost:8080/swagger |
| Liveness probe | http://localhost:8080/alive |
| Grafana: logs (Loki), traces (Tempo), metrics (`observability` profile, no login) | http://localhost:3000 |
| Prometheus (`observability` profile) | http://localhost:9090 |
| OTLP gRPC / HTTP (`observability` profile) | localhost:4317 / 4318 |

No database and no seeded users yet: Postgres and the admin accounts arrive in
Phase 1 together with the code that uses them (on-demand rule, backend §0.1).

## Develop without containers

```bash
# backend
cd backend/ucp-integrator-api
dotnet build && dotnet test
dotnet run --project src/Api                 # http://localhost:8080/swagger

# frontend
cd frontend/ucp-integrator-ui
npm ci
npm run dev                                  # http://localhost:5173
npm run typecheck && npm run lint && npm test && npm run e2e
```
