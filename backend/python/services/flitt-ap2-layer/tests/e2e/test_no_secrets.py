"""No secret leaves the layer in a log line, an error body or a page (D4 row 18) [N16i].

Runs the `in-limit`, `over-budget-approval` and `refund` scenarios in process, with Flitt
faked in `real` mode (its answers repeat the saved-card token, as the test merchant's do),
then forces an SQL error and a Flitt error on the shop door, and reads the person's pages.
Then no log line, no error body (any answer with status 400 or more) and no HTML page may
hold: a payment token (`ap2t_` and more than 8 further characters), the saved-card token,
the session secret, the demo password, a shop key, or a private key member (`d` of the
layer's two keys and of the agent's key, or any `"d":` member).
"""

import re
import secrets
import sys
import uuid
from collections.abc import Awaitable, Callable
from pathlib import Path
from typing import Any

import httpx2
import pytest
from sqlalchemy import select

from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db.schema import cards, payment_requests, payments, proposals
from flitt_ap2_layer.services import charges
from flitt_ap2_layer.settings import Settings as LayerSettings
from mock_client.scenarios import World, checkout, list_shops, request_payment, set_limits
from mock_client.settings import SHOP_A
from mock_client.settings import Settings as MockSettings

sys.path.insert(0, str(Path(__file__).parent))
from e2e_support import DEV_REGISTRY, SHOP_KEYS, Exchange, FakeFlitt, shop_auth  # noqa: E402

pytestmark = [pytest.mark.anyio, pytest.mark.integration]

Run = Callable[[str], Awaitable[tuple[int, str]]]
LINES = [{"id": "tea-01", "title": "Georgian tea, 100 g", "price": 4000, "quantity": 2}]
TOKEN = re.compile(r"ap2t_[A-Za-z0-9_-]{9,}")
PRIVATE_MEMBER = re.compile(r'"d"\s*:')
SESSION_SECRET = "session-secret-" + secrets.token_hex(16)
PASSWORD = "demo-pw-" + secrets.token_hex(8)


@pytest.fixture
def layer_settings(make_settings: Callable[..., LayerSettings]) -> LayerSettings:
    return make_settings(
        shop_registry_path=DEV_REGISTRY,
        demo_password=PASSWORD,
        session_secret=SESSION_SECRET,
        flitt_charge_mode="real",
        flitt_refund_mode="real",
    )


@pytest.fixture
def mock_settings(mock_settings: MockSettings) -> MockSettings:
    return mock_settings.model_copy(update={"demo_password": PASSWORD})


@pytest.fixture
def fake_flitt() -> FakeFlitt:
    return FakeFlitt()


@pytest.fixture
def flitt_transport(fake_flitt: FakeFlitt) -> httpx2.AsyncBaseTransport:
    return fake_flitt.transport


async def charge(client: httpx2.AsyncClient, w: World, limits: Any) -> tuple[str, httpx2.Response]:
    """One purchase at shop A, charged on the shop door; returns the token and the answer."""
    purchase = await checkout(w, limits, SHOP_A, LINES)
    payment = await request_payment(w, purchase)
    answer = await client.post(
        "/shop/v1/charges",
        headers=shop_auth(SHOP_A),
        json={
            "token": payment.token,
            "checkout_hash": purchase.transaction_id,
            "amount": purchase.amount,
            "currency": purchase.currency,
            "shop_order_ref": f"order-{uuid.uuid4().hex[:8]}",
        },
    )
    return payment.token, answer


async def test_no_secret_in_logs_error_bodies_or_pages(
    scenario: Run,
    world: tuple[World, Any],
    layer_client: httpx2.AsyncClient,
    layer_ctx: AppContext,
    fake_flitt: FakeFlitt,
    exchanges: list[Exchange],
    capsys: pytest.CaptureFixture[str],
    monkeypatch: pytest.MonkeyPatch,
) -> None:
    for name in ("in-limit", "over-budget-approval", "refund"):
        code, out = await scenario(name)
        assert code == 0, out

    w, _ = world
    await list_shops(w)
    limits = await set_limits(w, amount_max=10000, budget_max=None, shop_ids=[SHOP_A])
    tokens: list[str] = []

    # A forced Flitt error: Flitt refuses the charge, and its message repeats the card token.
    fake_flitt.charge = "rejected"
    token, answer = await charge(layer_client, w, limits)
    tokens.append(token)
    assert answer.status_code == 502, answer.text
    assert answer.json()["error"]["code"] == "psp_error"
    fake_flitt.charge = "approved"

    # A forced SQL error: the new Flitt order id collides with a stored payment's.
    async with layer_ctx.engines.read.connect() as conn:
        used = await conn.scalar(select(payments.c.flitt_order_id).limit(1))
    monkeypatch.setattr(charges, "new_pay_order_id", lambda: used)
    token, answer = await charge(layer_client, w, limits)
    tokens.append(token)
    assert answer.status_code == 500, answer.text
    assert answer.json()["error"]["code"] == "internal_error"
    monkeypatch.undo()

    # The person's pages, with the session the scenarios signed in with.
    async with layer_ctx.engines.read.connect() as conn:
        proposal_ids = (await conn.scalars(select(proposals.c.id))).all()
        request_ids = (
            await conn.scalars(
                select(payment_requests.c.id).where(payment_requests.c.broken_limits.is_not(None))
            )
        ).all()
        rectokens = [r for r in (await conn.scalars(select(cards.c.rectoken))).all() if r]
    for path in ["/", "/audit", "/card", "/demo"]:
        assert (await layer_client.get(path)).status_code == 200, path
    for proposal_id in proposal_ids:
        await layer_client.get(f"/limits/{proposal_id}")
    for request_id in request_ids:
        await layer_client.get(f"/approvals/{request_id}")

    logs = capsys.readouterr()
    assert "unhandled_error" in logs.err  # the SQL error was logged, by class name only
    texts = {"log": logs.err + logs.out}
    for n, x in enumerate(exchanges):
        if x.status >= 400:
            texts[f"error body {x.method} {x.path} {x.status} #{n}"] = x.body.decode()
        if x.headers.get("content-type", "").startswith("text/html"):
            texts[f"page {x.path} #{n}"] = x.body.decode()
    assert any(k.startswith("page /approvals/") for k in texts)
    assert any(k.startswith("error body") for k in texts)

    keys = layer_ctx.keys
    forbidden = {
        "saved-card token": rectokens,
        "session secret": [SESSION_SECRET],
        "demo password": [PASSWORD],
        "shop key": list(SHOP_KEYS.values()),
        "private key member": [
            str(keys.consent["d"]),
            str(keys.receipt["d"]),
            str(w.agent.key["d"]),
        ],
        "payment token": [t[8:] for t in tokens],
    }
    assert rectokens
    found: list[str] = []
    for where, text in texts.items():
        if TOKEN.search(text):
            found.append(f"payment token in {where}")
        if PRIVATE_MEMBER.search(text):
            found.append(f'"d" member in {where}')
        for what, values in forbidden.items():
            if any(value in text for value in values):
                found.append(f"{what} in {where}")
    assert not found, "\n".join(found)
