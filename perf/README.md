# Load tests (k6)

Scenarios for the gateway's UCP REST surface, run in the compose network against the mock shop. Results and
targets: [`docs/performance/baseline.md`](../docs/performance/baseline.md).

| Script | What it does | Knobs |
|---|---|---|
| `k6/catalog.js` | search with varying text, then look up the first three hits | `RATE` iterations/s (default 50), `DURATION` (2m) |
| `k6/checkout.js` | create → address → option + discount → get → cancel; optional `/complete` with cash on delivery beside it | `RATE` checkouts/s (10), `COMPLETE_PER_MIN` (0 = off), `DURATION` (2m) |

Each request is tagged with its operation, and every operation has its own p95/p99 threshold, so k6 exits non-zero
when one slow endpoint misses its target.

```bash
docker compose up -d --build --wait postgres redis rabbitmq mock-shop api worker
python backend/ucp-integrator-api/conformance/prepare.py     # publish the mock shop connector, admit unsigned test agents
docker compose -f docker-compose.yml -f perf/docker-compose.perf.yml up -d agent-profile
docker compose -f docker-compose.yml -f perf/docker-compose.perf.yml run --rm k6 run /scripts/catalog.js
docker compose restart mock-shop                              # fresh stock (120 units) before completing checkouts
docker compose -f docker-compose.yml -f perf/docker-compose.perf.yml run --rm -e COMPLETE_PER_MIN=30 k6 run /scripts/checkout.js
```

Add `--summary-export /results/<name>.json` to keep a run; `perf/results/` is ignored by git.

`prepare.py` turns off "require signed requests" and auto-allows new agents on the local gateway. Never run it
against a real deployment.
