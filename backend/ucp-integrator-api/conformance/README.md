# UCP conformance

The `conformance` CI job runs the official [UCP conformance suite](https://github.com/Universal-Commerce-Protocol/conformance)
(core and shopping) against the api and the Worker with the mock-shop connector published, all from
`docker-compose.yml`. The Worker sends the order webhooks to the suite's mock receiver on the host
(`--webhook_base_url`, default `http://host.docker.internal:8284`).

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
docker compose up -d --build postgres redis rabbitmq mock-shop api worker
CONFORMANCE_DIR=../conformance bash backend/ucp-integrator-api/conformance/run.sh
```

Tests the suite skips by itself: those for capabilities the gateway does not advertise yet (buyer consent, PLAN
Phase 7), those whose triggers are not declared (known customers with stored addresses need identity linking,
Phase 7; free-shipping thresholds and fixed-amount codes, which the mock shop does not have), and those that need
endpoints no UCP release defines: `PUT /orders/{id}` and the `/testing/simulate-shipping` hook. The gateway answers
those 405 and 404, which the suite reads as "not offered". Order updates after shipping are covered instead by the
api's end-to-end tests, which ship through the mock shop.

The mock shop keeps its stock and orders in memory: restart it (`docker compose restart mock-shop`) before running the
suite again locally, or its items run out of stock.

When a phase lands a capability, delete its entries from `expected_failures.txt`; the gate fails until you do.

### Against WooCommerce

`CONFORMANCE_STORE=woocommerce` runs the same suite through a gateway that sells from the WooCommerce dev shop
(`backend/ucp-integrator-woocommerce-plugin/dev`), with the files in `woocommerce/`. Those are the same claims and
fixtures, adjusted to that shop's data: item `11` (Georgian Honey 500g, 24.50 GEL), out-of-stock `18`, codes
`WELCOME10` and `SUPRA20`, and option `flat_rate:1` for both destinations. `prepare.py` publishes the `woocommerce`
template, with the wallet path added, because the dev shop's test gateway takes the suite's tokens and declines
`tok_declined`. The ids are those `setup.sh` gives a fresh shop (`docker compose down -v` first). The CI job
`woocommerce` runs it:

```bash
cd backend/ucp-integrator-woocommerce-plugin/dev && docker compose up -d --wait
MSYS_NO_PATHCONV=1 docker compose run --rm -e UCP_WEBHOOK_URL=http://host.docker.internal:8081/platform/webhooks/orders cli sh /setup.sh
cd ../../..
docker compose -p ucp-integrator-woo -f docker-compose.yml -f docker-compose.woocommerce.yml up -d --build --wait postgres redis rabbitmq api worker
CONFORMANCE_STORE=woocommerce API_URL=http://localhost:8081 CONFORMANCE_DIR=../conformance bash backend/ucp-integrator-api/conformance/run.sh
```

### The `common` suite (payments)

`run.sh` runs `core,shopping`. The `common` suite's payment tests are not in the gate:

- `common.payments.ap2_test` serves its AP2 agent profile and sends it as `http://localhost:{mock_agent_port}/...`,
  hard-coded, so it reaches only a gateway running on the host, not one in compose. Its one live test
  (completion without a mandate answers `mandate_required`) is covered by the api's end-to-end test
  `PaymentTests.Ap2_SignsEveryCheckout_AndRefusesCompletionWithoutAMandate`; the suite skips the mandate-completion
  test itself until it has a signed SD-JWT fixture.
- `card_credential_test` and `token_binding_test` exercise a raw card credential and a token-binding handler, which
  this gateway does not offer (ADR-0013: card data never passes through the gateway).
