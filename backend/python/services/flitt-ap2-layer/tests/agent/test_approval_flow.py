"""Exception approval end to end in one app (T19): the agent's request pauses, the person
approves or refuses on `/approvals/{id}`, the agent's poll reads the token, the shop door
charges it (simulated Flitt), and the receipt's `reference` is the approval mandate's.

The gateway profile is served by a `MockTransport`; Flitt runs simulated. After every
test the ledger invariant holds: `reserved` equals issued tokens plus `charging` and
`needs_review` payments, `spent` equals the charged amounts.
"""

import asyncio
import json
import re
import sys
import uuid
from collections.abc import AsyncIterator, Awaitable, Callable
from pathlib import Path
from typing import Any

import httpx2
import pytest
from fastapi import FastAPI
from sqlalchemy import func, select

from ap2_mandates.checkout_jwt import checkout_hash
from ap2_mandates.constraints import PaymentAmount, PaymentInstrument
from ap2_mandates.mandates import close_payment
from ap2_mandates.receipts import PaymentReceipt, reference_of, verify_receipt
from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db.schema import mandate_sets, payment_requests, payment_tokens, payments

sys.path.insert(0, str(Path(__file__).parents[1]))
import checks_support as cs  # noqa: E402

pytestmark = pytest.mark.anyio

PATH = "/agent/v1/payment-requests"
SHOP_AUTH = {"Authorization": "Bearer dev-shop-a-key-not-a-secret"}
GATEWAY_KEY = cs.KEYS.gateways[cs.SHOP_A.id]


@pytest.fixture
async def app(make_app: Callable[..., Any]) -> FastAPI:
    def profile(request: httpx2.Request) -> httpx2.Response:
        return httpx2.Response(200, json={"keys": cs.KEYS.profile_keys(cs.SHOP_A.id)})

    return await make_app(transport=httpx2.MockTransport(profile))


# Ledger invariant after every test.


async def _sum(conn: Any, stmt: Any) -> int:
    return int((await conn.execute(stmt)).scalar_one())


async def assert_ledger(ctx: AppContext) -> None:
    async with ctx.engines.read.connect() as conn:
        for ms in (await conn.execute(select(mandate_sets))).all():
            issued = await _sum(
                conn,
                select(func.coalesce(func.sum(payment_tokens.c.amount), 0))
                .join(
                    payment_requests, payment_requests.c.id == payment_tokens.c.payment_request_id
                )
                .where(payment_requests.c.mandate_set_id == ms.id)
                .where(payment_tokens.c.state == "issued"),
            )
            open_ = await _sum(
                conn,
                select(func.coalesce(func.sum(payments.c.amount), 0))
                .where(payments.c.mandate_set_id == ms.id)
                .where(payments.c.state.in_(("charging", "needs_review"))),
            )
            charged = await _sum(
                conn,
                select(func.coalesce(func.sum(payments.c.amount), 0))
                .where(payments.c.mandate_set_id == ms.id)
                .where(payments.c.state.in_(("charged", "refunded"))),
            )
            assert ms.reserved == issued + open_, (ms.id, ms.reserved, issued, open_)
            assert ms.spent == charged, (ms.id, ms.spent, charged)


@pytest.fixture(autouse=True)
async def ledger_invariant(ctx: AppContext) -> AsyncIterator[None]:
    yield
    await assert_ledger(ctx)


# The person's browser.


@pytest.fixture
async def browser(app: FastAPI) -> AsyncIterator[httpx2.AsyncClient]:
    transport = httpx2.ASGITransport(app=app, raise_app_exceptions=False)
    async with httpx2.AsyncClient(transport=transport, base_url="http://localhost:8090") as c:
        yield c


def _csrf(html: str) -> str:
    found = re.search(r'name="csrf_token" value="([^"]*)"', html)
    assert found is not None
    return found.group(1)


async def sign_in(browser: httpx2.AsyncClient) -> str:
    page = await browser.get("/login")
    form = {"csrf_token": _csrf(page.text), "name": "demo", "password": "demo-password"}
    assert (await browser.post("/login", data=form)).status_code == 303
    return _csrf((await browser.get("/")).text)


async def press(browser: httpx2.AsyncClient, csrf: str, pr_id: str, decision: str) -> None:
    answer = await browser.post(
        f"/approvals/{pr_id}", data={"csrf_token": csrf, "decision": decision}
    )
    assert answer.status_code == 303, answer.text
    assert answer.headers["location"] == f"/approvals/{pr_id}"


# The agent and the shop.


def purchase(conf: Any, *, amount: int, checkout_id: str) -> tuple[dict[str, str], str]:
    jwt = cs.sign_checkout(cs.make_checkout(amount=amount, checkout_id=checkout_id), GATEWAY_KEY)
    chain = close_payment(
        conf.payment,
        agent_key=conf.agent_key,
        transaction_id=checkout_hash(jwt),
        payee=cs.payee_of(cs.SHOP_A),
        payment_amount=PaymentAmount(amount=amount, currency="GEL"),
        payment_instrument=PaymentInstrument(id=conf.card_id, type="card"),
        aud=conf.issuer,
        now=cs.NOW,
    )
    return {"payment_mandate": chain, "checkout_jwt": jwt}, jwt


async def ask(client: httpx2.AsyncClient, body: dict[str, str]) -> httpx2.Response:
    return await client.post(
        PATH,
        content=json.dumps(body).encode(),
        headers={"Idempotency-Key": str(uuid.uuid4()), "Content-Type": "application/json"},
    )


async def charge(
    client: httpx2.AsyncClient, token: str, jwt: str, amount: int, ref: str
) -> httpx2.Response:
    return await client.post(
        "/shop/v1/charges",
        headers=SHOP_AUTH,
        json={
            "token": token,
            "checkout_hash": checkout_hash(jwt),
            "amount": amount,
            "currency": "GEL",
            "shop_order_ref": ref,
        },
    )


async def verified_receipt(client: httpx2.AsyncClient, receipt: str) -> PaymentReceipt:
    jwks = (await client.get("/.well-known/jwks.json")).json()["keys"]
    claims = verify_receipt(receipt, [k for k in jwks if k["ap2_role"] == "receipt"])
    assert isinstance(claims, PaymentReceipt)
    return claims


async def ledger_of(ctx: AppContext, set_id: str) -> tuple[int, int, int | None]:
    async with ctx.engines.read.connect() as conn:
        row = (
            await conn.execute(
                select(
                    mandate_sets.c.spent, mandate_sets.c.reserved, mandate_sets.c.budget_max
                ).where(mandate_sets.c.id == set_id)
            )
        ).one()
    return int(row.spent), int(row.reserved), row.budget_max


async def approval_mandate_of(ctx: AppContext, pr_id: str) -> str:
    async with ctx.engines.read.connect() as conn:
        value = (
            await conn.execute(
                select(payment_requests.c.approval_mandate).where(payment_requests.c.id == pr_id)
            )
        ).scalar_one()
    assert isinstance(value, str)
    return value


# Tests.


async def test_approve_then_the_agent_reads_the_token_and_the_shop_charges_it(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    browser: httpx2.AsyncClient,
    make_confirmed_set: Callable[..., Awaitable[Any]],
) -> None:
    conf = await make_confirmed_set()  # 100.00 per purchase, 200.00 in total
    # Two purchases inside the limits, charged: 180.00 spent.
    for n in range(2):
        body, jwt = purchase(conf, amount=9000, checkout_id=f"ok{n}")
        allowed = await ask(agent_client, body)
        assert allowed.status_code == 201, allowed.text
        paid = await charge(agent_client, allowed.json()["token"], jwt, 9000, f"o{n}")
        assert paid.status_code == 200, paid.text
    assert await ledger_of(ctx, conf.mandate_set_id) == (18000, 0, 20000)

    # The third breaks the budget: it waits for the person.
    body, jwt = purchase(conf, amount=9000, checkout_id="over")
    paused = await ask(agent_client, body)
    assert paused.status_code == 202, paused.text
    pr_id = paused.json()["payment_request_id"]
    assert paused.json()["approval_url"].endswith(f"/approvals/{pr_id}")
    poll = (await agent_client.get(f"{PATH}/{pr_id}")).json()
    assert poll["status"] == "pending_approval" and "token" not in poll

    csrf = await sign_in(browser)
    page = (await browser.get(f"/approvals/{pr_id}")).text
    assert "This takes you 70.00 GEL over your budget of 200.00 GEL" in page
    await press(browser, csrf, pr_id, "approve")

    # The agent's poll now carries the token.
    poll = (await agent_client.get(f"{PATH}/{pr_id}")).json()
    assert poll["status"] == "approved"
    assert poll["token_state"] == "issued"
    token = poll["token"]
    assert token.startswith("ap2t_")
    assert await ledger_of(ctx, conf.mandate_set_id) == (18000, 9000, 20000)

    paid = await charge(agent_client, token, jwt, 9000, "o-over")
    assert paid.status_code == 200, paid.text
    claims = await verified_receipt(agent_client, paid.json()["receipt"])
    assert claims.reference == reference_of(await approval_mandate_of(ctx, pr_id))

    # Over the budget by exactly this approved purchase's excess, nothing more.
    spent, held, budget = await ledger_of(ctx, conf.mandate_set_id)
    assert (spent, held) == (27000, 0)
    assert budget is not None and spent - budget == 9000 - 2000

    poll = (await agent_client.get(f"{PATH}/{pr_id}")).json()
    assert poll["status"] == "approved"
    assert poll["payment"]["status"] == "charged"
    assert "token" not in poll
    page = (await browser.get(f"/approvals/{pr_id}")).text
    assert "Now: Paid." in page
    assert '<meta http-equiv="refresh" content="2">' not in page


async def test_refuse_then_the_agent_reads_refused(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    browser: httpx2.AsyncClient,
    make_confirmed_set: Callable[..., Awaitable[Any]],
) -> None:
    conf = await make_confirmed_set()
    body, _ = purchase(conf, amount=15000, checkout_id="big")
    pr_id = (await ask(agent_client, body)).json()["payment_request_id"]
    csrf = await sign_in(browser)
    await press(browser, csrf, pr_id, "refuse")
    poll = (await agent_client.get(f"{PATH}/{pr_id}")).json()
    assert poll["status"] == "refused"
    assert "token" not in poll and "token_state" not in poll
    assert await ledger_of(ctx, conf.mandate_set_id) == (0, 0, 20000)
    # The same checkout is no longer live: the agent may ask again.
    again = await ask(agent_client, body)
    assert again.status_code == 202


async def test_ten_concurrent_approvals_issue_one_token(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    browser: httpx2.AsyncClient,
    make_confirmed_set: Callable[..., Awaitable[Any]],
) -> None:
    conf = await make_confirmed_set()
    body, jwt = purchase(conf, amount=15000, checkout_id="big")
    pr_id = (await ask(agent_client, body)).json()["payment_request_id"]
    csrf = await sign_in(browser)
    await asyncio.gather(*(press(browser, csrf, pr_id, "approve") for _ in range(10)))
    async with ctx.engines.read.connect() as conn:
        count = (
            await conn.execute(
                select(func.count())
                .select_from(payment_tokens)
                .where(payment_tokens.c.payment_request_id == pr_id)
            )
        ).scalar_one()
    assert count == 1
    assert await ledger_of(ctx, conf.mandate_set_id) == (0, 15000, 20000)
    token = (await agent_client.get(f"{PATH}/{pr_id}")).json()["token"]
    assert (await charge(agent_client, token, jwt, 15000, "o1")).status_code == 200
    assert await ledger_of(ctx, conf.mandate_set_id) == (15000, 0, 20000)
