# UCP conformance

The `conformance` CI job runs the official [UCP conformance suite](https://github.com/Universal-Commerce-Protocol/conformance)
(core and shopping) against the api with the mock-shop connector published, all from `docker-compose.yml`.

| File | What it is |
| --- | --- |
| `conformance_input.json` | What the gateway claims: release `2026-08-25`, its capabilities, the mock shop's items |
| `test_fixtures.json` | The mock shop's data the tests use: item `101` at 34.50 GEL, codes `WELCOME10` and `SUPRA20`, Tbilisi and Batumi destinations |
| `prepare.py` | Signs in as the development admin, opens the security policy to the suite's unsigned, unapproved agents, and publishes the mock-shop connector if none is published |
| `run.sh` | Prepares, runs the suite, and gates the result on `expected_failures.txt` |
| `expected_failures.txt` | The tests known to fail, each under its reason |
| `check_results.py` | Fails on any failure not listed, and on any listed test that now passes |

Locally, with the compose stack up and a checkout of the suite:

```bash
docker compose up -d --build postgres redis mock-shop api
CONFORMANCE_DIR=../conformance bash backend/ucp-integrator-api/conformance/run.sh
```

Tests the suite skips by itself: those for capabilities the gateway does not advertise yet (order, buyer consent,
payment; PLAN Phases 5 to 7), and those whose triggers are not declared (known customers with stored addresses need
identity linking, Phase 7; free-shipping thresholds and fixed-amount codes, which the mock shop does not have).

When a phase lands a capability, delete its entries from `expected_failures.txt`; the gate fails until you do.
