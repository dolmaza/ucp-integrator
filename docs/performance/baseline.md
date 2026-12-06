# Performance baseline — UCP catalog and checkout (2026-12-06)

PLAN Phase 11.1. Scripts: [`perf/k6/`](../../perf/k6/); how to run them: [`perf/README.md`](../../perf/README.md).
Re-run the same scenarios before and after any change that touches the request path, and add a column here.

## Targets (NFR)

One deployment serves one store. Agent traffic for a Georgian merchant is expected in the tens of requests per
second at peak; the targets leave an order of magnitude of headroom on a 2–4 vCPU VPS.

| Path | Target |
|---|---|
| `catalog.search`, `catalog.lookup` | p95 < 300 ms, p99 < 800 ms at 50 req/s, < 1 % errors |
| each checkout step (create, update, get, cancel, complete) | p95 < 600 ms, p99 < 1.5 s at 10 checkouts/s, < 1 % errors |

## Setup

| | |
|---|---|
| Stack | `docker-compose.yml` (api, worker, Postgres 18, Redis 8, RabbitMQ 4, mock shop), Development settings, no observability profile |
| Host | Windows 11, Docker Desktop (WSL 2), 20 logical CPUs, 8 GB for Docker |
| Store | mock shop, Generic REST connector published (`conformance/prepare.py`) |
| Agent | `perf/agent/profiles/load-agent.json`: catalog, cart, checkout, fulfillment, discount; **unsigned** requests (security policy opened by `prepare.py`); the profile is fetched once and cached |
| Load | k6 1.8 in the compose network, open model (`ramping-arrival-rate`): 30 s ramp, 2 min steady (1 min for step runs) |
| Checkout flow | create (1 line) → address (store quotes delivery) → option + discount code → get → cancel; `/complete` (cash on delivery) beside it at 30/min, which the mock shop's 120 units of stock allow |

Unsigned requests skip the RFC 9421 verification (one ES256 verify per request, well under a millisecond; the
signer's keys come from the cached profile). The numbers are a laptop's, not a VPS's: they compare runs, they do not
promise production capacity.

## Results

### Catalog (search, then lookup of the first three hits)

| Load | req/s | search p50 / p95 / p99 | lookup p50 / p95 / p99 | errors | api CPU | Postgres CPU |
|---|---|---|---|---|---|---|
| 50 it/s | 67 | 8 / 15 / 23 ms | 8 / 15 / 24 ms | 0 | 60 % | 26 % |
| 200 it/s | 248 | 5 / 10 / 20 ms | 5 / 10 / 17 ms | 0 | 137 % | 66 % |
| 400 it/s, **before** the pool fix | 496 | 5 / 11 / 53 ms | 5 / 11 / 25 ms | **5 (0.01 %)** | 234 % | 108 % |
| 400 it/s, after | 497 | 5 / 10 / 21 ms | 5 / 10 / 19 ms | 0 | — | — |

The mock shop sat at 0 % CPU: every search and lookup was answered from the Redis catalog cache. CPU is a share of
one core.

### Checkout

| Load | req/s | create p95 | address p95 | select p95 | get p95 | cancel p95 | complete p95 / p99 | errors |
|---|---|---|---|---|---|---|---|---|
| 10 checkouts/s + 30 completions/min | 46 | 23 ms | 17 ms | 24 ms | 15 ms | 15 ms | 41 / 86 ms | 0 |
| 40 checkouts/s | 161 | 42 ms | 21 ms | 43 ms | 17 ms | 34 ms | — | 0 |

At 40 checkouts/s: api 269 %, Postgres 92 %, mock shop 36 % CPU.

**Both targets are met with a wide margin** (catalog p95 15 ms against 300 ms; checkout steps p95 ≤ 41 ms against
600 ms). The first `/complete` calls after start-up take up to 2 s (JIT and first connections); steady state is
under 100 ms.

## Bottleneck found and fixed

**BN-1 — Postgres refused connections under bursts** (`53300: sorry, too many clients already`): 5 of 49,564
catalog requests at ~500 req/s failed with a 500.

- Root cause: the api had **two connection pools** to the same database — EF Core's (`UseNpgsql(connectionString)`)
  and the `NpgsqlDataSource` the Dapper read services, audit writer and connector resolver use — each allowed
  Npgsql's default of 100 connections. With the worker's two pools, the processes could ask for up to 400
  connections against Postgres' 100. Bounding the pool size in the connection string alone did not help (15 failures
  at the same load): two pools of 50 still reach 100.
- Fix: EF Core now uses the shared `NpgsqlDataSource` (`Infrastructure/DependencyInjection.cs`), so each process has
  one pool, and the pools are bounded in the connection strings — api 50, worker 20 — so at the limit requests wait
  for a connection rather than being refused (`docker-compose.yml`, `deploy/vps/compose.yml`).
- Result: 0 errors at ~500 req/s, catalog p99 back to ~20 ms.

## Measured, deliberately not optimized

Per catalog request the api runs about six short database transactions (`pg_stat_database` over 6,412 requests:
38,667 commits):

| Work per request | Why it is there | Cost | Decision |
|---|---|---|---|
| audit entry insert | the audit log records every UCP call (ADR-0018), written by a background queue | ~1 insert | keep: it is the product |
| published connector lookup (`connectors` ⋈ `connector_versions`) | the connector resolves the live version once per request; the parsed definition is cached | 1 small query | not worth a cache yet; a cache with invalidation on publish/rollback is the first step if Postgres CPU becomes the limit |
| payment settings read | payment handler negotiation | 1 small query | same as above |

At the target load these cost a few percent of one core. Revisit if a store's agent traffic approaches the 200 req/s
range on a 2 vCPU server.

## Re-running

```bash
docker compose up -d --build --wait postgres redis rabbitmq mock-shop api worker
python backend/ucp-integrator-api/conformance/prepare.py
docker compose -f docker-compose.yml -f perf/docker-compose.perf.yml up -d agent-profile
docker compose restart mock-shop        # fresh stock before a checkout run
docker compose -f docker-compose.yml -f perf/docker-compose.perf.yml run --rm -e RATE=50 k6 run /scripts/catalog.js
docker compose -f docker-compose.yml -f perf/docker-compose.perf.yml run --rm -e RATE=10 -e COMPLETE_PER_MIN=30 k6 run /scripts/checkout.js
```
