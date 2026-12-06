# mock-client

Plays the three callers of the Flitt AP2 layer, using only its public contracts
(HTTP as in `services/flitt-ap2-layer/CONTRACTS.md`, and the `ap2-mandates` package).
It never imports `flitt_ap2_layer`.

- **Stand-in gateway** (`gateway.py`): two shops on one server, picked by the `Host`
  header (`mock-gateway-a.localhost`, `mock-gateway-b.localhost`, port 8091). Serves
  `/.well-known/ucp` with `keys[]` and creates signed checkouts at
  `POST /checkout-sessions`. One ES256 key per shop under `MOCK_DATA_DIR/gateway/`.
- **Mock agent** (`agent.py`): its own ES256 key (`MOCK_DATA_DIR/agent.jwk`); signs every
  agent-door call with `ap2_mandates.httpsig.SignAuth(key, include_alg=False)`. This is
  the working example of an agent-door call that CONTRACTS.md section 4 points to.
- **Mock shop** (`shop.py`): the shop door with a Bearer shop key, and the answer mapping
  of CONTRACTS.md section 7 (only 200 `charged` is paid; 202, a timeout or
  `side_effects: "unknown"` is on hold, never a failure). Verifies receipts under the
  layer's JWKS key with `ap2_role: "receipt"`.
- **Person** (`user.py`): signs in with the demo user and presses the buttons of the
  user-door pages, as a browser would. It decides limits and approvals only with
  `--auto-approve`; in every run it reads `/audit` at the end ("Chain verified: yes") and,
  in `decline`, arms the decline switch on `/demo`. So every scenario needs
  `DEMO_PASSWORD`.

## Commands

From `backend/python`:

```
uv run python -m mock_client --help
uv run python -m mock_client serve                      # the stand-in gateway; stays up
uv run python -m mock_client in-limit                   # prints the address to open, then polls
uv run python -m mock_client in-limit --auto-approve    # does the person's steps itself (tests)
```

Scenarios: `in-limit`, `over-budget-approval`, `wrong-agent-key`, `replay`, `reused-token`,
`decline`, `refund`, `two-shops` (`--help` says what each shows).

Exit status: 0 passed, 1 a step failed (it prints `code`, `rule`, `fix`, `request_id`),
2 a usage error. Nothing waits for the keyboard. Settings: `.env.example`.

## For the end-to-end tests and new scenarios

```python
from mock_client.scenarios import run_scenario

status = await run_scenario(
    "in-limit",
    layer_client=...,  # httpx2.AsyncClient with base_url = the layer
    gateway_client=...,  # httpx2.AsyncClient that reaches http://mock-gateway-*.localhost:8091
    settings=Settings(...),
    out=io.StringIO(),
    auto_approve=True,
    clock=layer_clock,  # optional: `now` for the closed mandates, default the real time
)
```

A scenario is an `async def name(w: World) -> None` built from the helpers in
`scenarios.py` (`list_shops`, `set_limits`, `checkout`, `request_payment`, `charge`,
`read_result`, `finish`) and added to `SCENARIOS`. `finish` reads `/audit`, then prints
the summary.

The fake layer in `tests/conftest.py` is test-only, written from CONTRACTS.md; it tests
the client alone (answer mapping, holds, retries). The run against the real layer app is
`services/flitt-ap2-layer/tests/e2e/test_stage1_purchase.py` and `test_stage2_control.py`.
