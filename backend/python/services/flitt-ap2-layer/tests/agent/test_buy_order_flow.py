"""A buy order end to end through the real routes (T20): the agent proposes a buy order,
the person confirms it on the limits page, a checkout with exactly the asked-for items
gets a token, and a checkout with other items is denied with a signed error receipt
(part 02 section 9, row 12 `checkout.line_items`)."""

import json
import re
import sys
import uuid
from collections.abc import Awaitable, Callable
from pathlib import Path
from typing import Any

import httpx2
import pytest
from fastapi import FastAPI
from sqlalchemy import select

from ap2_mandates import receipts
from ap2_mandates.checkout_jwt import checkout_hash
from ap2_mandates.constraints import PaymentAmount, PaymentInstrument
from ap2_mandates.mandates import close_payment
from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db.schema import mandate_sets, payment_requests

sys.path.insert(0, str(Path(__file__).parents[1]))
import checks_support as cs  # noqa: E402

pytestmark = pytest.mark.anyio

PATH = "/agent/v1/payment-requests"
GATEWAY_KEY = cs.KEYS.gateways[cs.SHOP_A.id]
DEMO_PASSWORD = "demo-password"  # tests/conftest.py make_settings
CSRF_RE = re.compile(r'name="csrf_token" value="([^"]*)"')
REQUIREMENTS = [
    {
        "id": "tea",
        "quantity": 2,
        "acceptable_items": [
            {"id": "tea-01", "title": "Green tea"},
            {"id": "tea-02", "title": "Black tea"},
        ],
    },
    {"id": "cup", "quantity": 1, "acceptable_items": [{"id": "cup-01", "title": "Cup"}]},
]


@pytest.fixture
async def app(make_app: Callable[..., Any]) -> FastAPI:
    def profile(request: httpx2.Request) -> httpx2.Response:
        return httpx2.Response(200, json={"keys": cs.KEYS.profile_keys(cs.SHOP_A.id)})

    return await make_app(transport=httpx2.MockTransport(profile))


def csrf_of(html: str) -> str:
    found = CSRF_RE.search(html)
    assert found is not None, "page has no csrf_token field"
    return found.group(1)


async def confirm_on_the_page(client: httpx2.AsyncClient, proposal_id: str) -> None:
    """Sign in as the demo user and press Allow on `/limits/{proposal_id}`."""
    login = await client.get("/login")
    form = {"csrf_token": csrf_of(login.text), "name": "demo", "password": DEMO_PASSWORD}
    assert (await client.post("/login", data=form)).status_code == 303
    page = await client.get(f"/limits/{proposal_id}")
    assert page.status_code == 200
    assert "Green tea" in page.text
    answer = await client.post(
        f"/limits/{proposal_id}", data={"decision": "allow", "csrf_token": csrf_of(page.text)}
    )
    assert answer.status_code == 303
    assert answer.headers["location"] == "/"


def buy(conf: dict[str, Any], agent_key: Any, lines: list[tuple[str, int]]) -> dict[str, str]:
    """A payment-request body for a checkout at shop A with `lines`, closed by the agent."""
    jwt = cs.sign_checkout(
        cs.buy_checkout(lines, checkout_id=f"chk_{uuid.uuid4().hex[:8]}"), GATEWAY_KEY
    )
    chain = close_payment(
        conf["mandates"]["payment"],
        agent_key=agent_key,
        transaction_id=checkout_hash(jwt),
        payee=cs.payee_of(cs.SHOP_A),
        payment_amount=PaymentAmount(amount=cs.AMOUNT, currency="GEL"),
        payment_instrument=PaymentInstrument(id=conf["instrument"]["id"], type="card"),
        aud=conf["issuer"],
        now=cs.NOW,
    )
    return {"payment_mandate": chain, "checkout_jwt": jwt}


async def post(client: httpx2.AsyncClient, body: dict[str, str]) -> httpx2.Response:
    return await client.post(
        PATH,
        content=json.dumps(body).encode(),
        headers={"Idempotency-Key": str(uuid.uuid4()), "Content-Type": "application/json"},
    )


async def test_buy_order_allows_the_asked_items_and_denies_others(
    ctx: AppContext,
    client: httpx2.AsyncClient,
    agent_client: httpx2.AsyncClient,
    agent_key: Any,
    proposal_body: Callable[..., dict[str, Any]],
    save_card: Callable[[], Awaitable[str]],
) -> None:
    await save_card()
    proposed = await agent_client.post(
        "/agent/v1/limits/proposals",
        json=proposal_body(kind="buy_order", line_items=REQUIREMENTS),
        headers={"Idempotency-Key": str(uuid.uuid4())},
    )
    assert proposed.status_code == 201, proposed.text
    proposal_id = proposed.json()["proposal_id"]

    await confirm_on_the_page(client, proposal_id)

    read = await agent_client.get(f"/agent/v1/limits/proposals/{proposal_id}")
    conf = read.json()
    assert conf["status"] == "confirmed"

    # Exactly the asked-for units (one of each acceptable tea, and the cup): a token.
    allowed = await post(
        agent_client, buy(conf, agent_key, [("tea-01", 1), ("tea-02", 1), ("cup-01", 1)])
    )
    assert allowed.status_code == 201, allowed.text
    assert allowed.json()["status"] == "allowed"
    assert allowed.json()["token"].startswith("ap2t_")

    # A mug instead of the cup: denied at row 12 with a signed error receipt.
    body = buy(conf, agent_key, [("tea-01", 2), ("mug-01", 1)])
    denied = await post(agent_client, body)
    assert denied.status_code == 403, denied.text
    answer = denied.json()
    assert (answer["error"]["code"], answer["error"]["rule"]) == (
        "mandate_scope_mismatch",
        "checkout.line_items",
    )
    assert answer["status"] == "denied"
    receipt = receipts.verify_receipt(answer["receipt"], ctx.keys.jwks()["keys"])
    assert isinstance(receipt, receipts.ErrorReceipt)
    assert (receipt.payment_id, receipt.error) == (
        answer["payment_request_id"],
        "mandate_scope_mismatch",
    )
    assert receipt.reference == receipts.chain_reference(body["payment_mandate"])

    async with ctx.engines.read.connect() as conn:
        row = (
            await conn.execute(
                select(payment_requests).where(
                    payment_requests.c.id == answer["payment_request_id"]
                )
            )
        ).one()
        reserved = (
            await conn.execute(
                select(mandate_sets.c.reserved).where(mandate_sets.c.id == conf["mandate_set_id"])
            )
        ).scalar_one()
    assert (row.state, row.live, row.deny_rule) == ("denied", 0, "checkout.line_items")
    assert row.error_receipt == answer["receipt"]
    # Only the allowed purchase holds budget.
    assert reserved == cs.AMOUNT
