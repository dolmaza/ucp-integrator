# UCP conformance

The `conformance` CI job runs the official [UCP conformance suite](https://github.com/Universal-Commerce-Protocol/conformance)
(core and shopping) against the api with the mock-shop connector published, all from `docker-compose.yml`.

| File | What it is |
| --- | --- |
| `conformance_input.json` | What the gateway claims: release `2026-08-25`, its capabilities, the mock shop's items |
| `test_fixtures.json` | The mock shop's data the tests use: item `101` at 34.50 GEL, codes `WELCOME10` and `SUPRA20`, Tbilisi and Batumi destinations |
| `prepare.py` | Signs in as the development admin, opens the security policy to the suite's unsigned, unapproved agents, switches on the wallet payment path, and publishes the mock-shop connector if none is published |
| `test_data/` | What completion pays with (`--test_data_dir`): card tokens for the `wallet` handler, `instr_fail` carrying `tok_declined`, which the mock shop declines; Tbilisi billing addresses |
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

### The `common` suite (payments)

`run.sh` runs `core,shopping`. The `common` suite's payment tests are not in the gate:

- `common.payments.ap2_test` serves its AP2 agent profile and sends it as `http://localhost:{mock_agent_port}/...`,
  hard-coded, so it reaches only a gateway running on the host, not one in compose. Its one live test
  (completion without a mandate answers `mandate_required`) is covered by the api's end-to-end test
  `PaymentTests.Ap2_SignsEveryCheckout_AndRefusesCompletionWithoutAMandate`; the suite skips the mandate-completion
  test itself until it has a signed SD-JWT fixture.
- `card_credential_test` and `token_binding_test` exercise a raw card credential and a token-binding handler, which
  this gateway does not offer (ADR-0013: card data never passes through the gateway).
