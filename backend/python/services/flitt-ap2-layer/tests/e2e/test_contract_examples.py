"""Every JSON answer example of CONTRACTS.md for the agent door (section 3) and the shop
door (section 6) has the field names the real route returns [Q12].

The examples are documentation, so only the key structure is compared, never the values:
objects by their key sets (nested objects too), arrays by their first element. The real
answers come from one in-process run of the real layer and the real mock client, with
Flitt faked in `real` mode so that the answers simulated Flitt cannot give (a 202 of a
charge, a 202 and a 502 of a refund) are reached too. Each example must match at least
one recorded answer of the same route and HTTP status.
"""

import json
import re
import sys
import uuid
from collections.abc import Awaitable, Callable
from pathlib import Path
from typing import Any

import httpx2
import pytest

from ap2_mandates import httpsig
from flitt_ap2_layer.settings import Settings as LayerSettings
from mock_client.scenarios import World, checkout, list_shops, request_payment, set_limits
from mock_client.settings import SHOP_A, SHOP_B

sys.path.insert(0, str(Path(__file__).parent))
from e2e_support import (  # noqa: E402
    DEMO_PASSWORD,
    DEV_REGISTRY,
    Exchange,
    FakeFlitt,
    shop_auth,
)

pytestmark = pytest.mark.anyio

CONTRACTS = Path(__file__).resolve().parents[2] / "CONTRACTS.md"
SHOP_A_AUTH = shop_auth(SHOP_A)
LINES = [{"id": "tea-01", "title": "Georgian tea, 100 g", "price": 4000, "quantity": 2}]

# Section of CONTRACTS.md -> (method, path pattern) of the route its examples answer.
ROUTES: dict[str, tuple[str, str]] = {
    "3.1": ("GET", r"/agent/v1/shops"),
    "3.2": ("POST", r"/agent/v1/limits/proposals"),
    "3.3": ("GET", r"/agent/v1/limits/proposals/[^/]+"),
    "3.4": ("POST", r"/agent/v1/payment-requests"),
    "3.5": ("GET", r"/agent/v1/payment-requests/[^/]+"),
    "3.6": ("POST", r"/agent/v1/payment-requests/[^/]+/release"),
    "6.1": ("POST", r"/shop/v1/charges"),
    "6.2": ("GET", r"/shop/v1/payments/[^/]+"),
    "6.3": ("POST", r"/shop/v1/payments/[^/]+/refunds"),
    "6.4": ("POST", r"/shop/v1/tokens/void"),
}

Run = Callable[[str], Awaitable[tuple[int, str]]]


def examples() -> list[tuple[str, int, str]]:
    """`(section, status, JSON text)` of every "Response …:" block of sections 3 and 6
    (a subsection such as 3.4.1 counts as its parent)."""
    found: list[tuple[str, int, str]] = []
    section: str | None = None
    lines = CONTRACTS.read_text(encoding="utf-8").splitlines()
    for i, line in enumerate(lines):
        heading = re.match(r"#{3,4} (\d+\.\d+)[ .]", line)
        if heading:
            section = heading.group(1)
            continue
        answer = re.fullmatch(r"Response(?: (\d{3}))?(?: \(.*\))?:", line.strip())
        if answer is None or section not in ROUTES or lines[i + 1] != "```json":
            continue
        end = lines.index("```", i + 2)
        found.append((section, int(answer.group(1) or 200), "\n".join(lines[i + 2 : end])))
    return found


def placeholders(text: str) -> str:
    """The examples write `…` for values; make each one a JSON value (structure only)."""
    text = re.sub(r"(?<=[:\[,])\s*…", ' "…"', text)
    return text


def shape(value: Any) -> Any:
    if isinstance(value, dict):
        return {key: shape(item) for key, item in value.items()}
    if isinstance(value, list):
        return [shape(value[0])] if value else []
    return None


def keys_only(value: Any) -> Any:
    """`shape` with dicts as sorted key lists, for a readable assertion message."""
    if isinstance(value, dict):
        return {key: keys_only(item) for key, item in sorted(value.items())}
    if isinstance(value, list):
        return [keys_only(item) for item in value]
    return None


@pytest.fixture
def layer_settings(make_settings: Callable[..., LayerSettings]) -> LayerSettings:
    return make_settings(
        shop_registry_path=DEV_REGISTRY,
        demo_password=DEMO_PASSWORD,
        flitt_charge_mode="real",
        flitt_refund_mode="real",
    )


@pytest.fixture
def fake_flitt() -> FakeFlitt:
    return FakeFlitt()


@pytest.fixture
def flitt_transport(fake_flitt: FakeFlitt) -> httpx2.AsyncBaseTransport:
    return fake_flitt.transport


async def charged(w: World, client: httpx2.AsyncClient, limits: Any) -> tuple[str, str]:
    """One purchase at shop A, allowed and charged; returns `(payment_request_id, payment_id)`."""
    purchase = await checkout(w, limits, SHOP_A, LINES)
    payment = await request_payment(w, purchase)
    answer = await client.post(
        "/shop/v1/charges",
        headers=SHOP_A_AUTH,
        json={
            "token": payment.token,
            "checkout_hash": purchase.transaction_id,
            "amount": purchase.amount,
            "currency": purchase.currency,
            "shop_order_ref": f"order-{uuid.uuid4().hex[:8]}",
        },
    )
    return payment.payment_request_id, answer.json()["payment_id"]


async def refund(client: httpx2.AsyncClient, payment_id: str, amount: int) -> httpx2.Response:
    return await client.post(
        f"/shop/v1/payments/{payment_id}/refunds",
        headers=SHOP_A_AUTH | {"Idempotency-Key": str(uuid.uuid4())},
        json={"amount": amount, "currency": "GEL"},
    )


async def test_every_example_has_the_keys_of_the_real_answer(
    scenario: Run,
    world: tuple[World, Any],
    layer_client: httpx2.AsyncClient,
    fake_flitt: FakeFlitt,
    exchanges: list[Exchange],
) -> None:
    # The scenarios give most answers: 201, 202 and 403 of a payment request, the GET of
    # an approved request, a charge's 200 and 402, refunds, the payment read.
    for name in ("in-limit", "over-budget-approval", "wrong-agent-key", "decline", "refund"):
        code, out = await scenario(name)
        assert code == 0, out

    w, _ = world
    await list_shops(w)
    limits = await set_limits(w, amount_max=10000, budget_max=None, shop_ids=[SHOP_A, SHOP_B])

    # Release of an allowed token (200), then of a charged one (409).
    purchase = await checkout(w, limits, SHOP_A, LINES)
    payment = await request_payment(w, purchase)
    await w.agent.release(payment.payment_request_id)
    request_id, payment_id = await charged(w, layer_client, limits)
    await layer_client.post(
        f"/agent/v1/payment-requests/{request_id}/release",
        json={"reason": "abandoned"},
        headers={"Idempotency-Key": str(uuid.uuid4())},
        auth=httpsig.SignAuth(w.agent.key, include_alg=False),
    )

    # Void of a token (200).
    purchase = await checkout(w, limits, SHOP_A, LINES)
    payment = await request_payment(w, purchase)
    await w.shops[SHOP_A].void(payment.token)

    # A charge Flitt has not confirmed (202), a refund still pending (202), a refund
    # Flitt declined (502).
    fake_flitt.charge = "processing"
    await charged(w, layer_client, limits)
    fake_flitt.charge = "approved"
    fake_flitt.reverse = "processing"
    _, payment_id = await charged(w, layer_client, limits)
    assert (await refund(layer_client, payment_id, 3000)).status_code == 202
    fake_flitt.reverse = "declined"
    _, payment_id = await charged(w, layer_client, limits)
    assert (await refund(layer_client, payment_id, 3000)).status_code == 502

    listed = examples()
    assert len(listed) >= 18, "the example parser found too few examples"
    seen_routes = {section for section, _, _ in listed}
    assert seen_routes == set(ROUTES), seen_routes ^ set(ROUTES)
    problems: list[str] = []
    for section, status, text in listed:
        method, pattern = ROUTES[section]
        try:
            example = shape(json.loads(placeholders(text)))
        except ValueError as exc:
            problems.append(f"{section} {status}: example is not JSON ({exc})")
            continue
        real = [
            shape(x.json())
            for x in exchanges
            if x.method == method
            and re.fullmatch(pattern, x.path)
            and x.status == status
            and x.is_json
        ]
        if not real:
            problems.append(f"{section} {status}: no real answer recorded for {method} {pattern}")
        elif example not in real:
            problems.append(
                f"{section} {status}: example keys {keys_only(example)} match none of "
                f"{[keys_only(r) for r in real][:3]}"
            )
    assert not problems, "\n".join(problems)
