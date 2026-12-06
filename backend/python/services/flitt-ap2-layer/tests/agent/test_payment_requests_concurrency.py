"""Payment requests at the same time (part 02 sections 4 and 5; R1, R4, N16o): real tasks
with `asyncio.gather` on one app and one SQLite file."""

import asyncio
import json
import sys
import uuid
from collections import Counter
from collections.abc import Awaitable, Callable
from pathlib import Path
from typing import Any

import httpx2
import pytest
from fastapi import FastAPI
from sqlalchemy import func, select

from ap2_mandates.checkout_jwt import checkout_hash
from ap2_mandates.constraints import PaymentAmount, PaymentInstrument
from ap2_mandates.mandates import close_payment
from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db.schema import mandate_sets, payment_requests, payment_tokens

sys.path.insert(0, str(Path(__file__).parents[1]))
import checks_support as cs  # noqa: E402

pytestmark = pytest.mark.anyio

START = 1_796_552_100
PATH = "/agent/v1/payment-requests"
GATEWAY_KEY = cs.KEYS.gateways[cs.SHOP_A.id]
N = 10


@pytest.fixture
async def app(make_app: Callable[..., Any]) -> FastAPI:
    def profile(_request: httpx2.Request) -> httpx2.Response:
        return httpx2.Response(200, json={"keys": cs.KEYS.profile_keys(cs.SHOP_A.id)})

    return await make_app(transport=httpx2.MockTransport(profile))


def body_for(conf: Any, *, amount: int = 2500, checkout_id: str = "chk_1") -> bytes:
    jwt = cs.sign_checkout(cs.make_checkout(amount=amount, checkout_id=checkout_id), GATEWAY_KEY)
    chain = close_payment(
        conf.payment,
        agent_key=conf.agent_key,
        transaction_id=checkout_hash(jwt),
        payee=cs.payee_of(cs.SHOP_A),
        payment_amount=PaymentAmount(amount=amount, currency="GEL"),
        payment_instrument=PaymentInstrument(id=conf.card_id, type="card"),
        aud=conf.issuer,
        now=START,
    )
    return json.dumps({"payment_mandate": chain, "checkout_jwt": jwt}).encode()


async def post(client: httpx2.AsyncClient, body: bytes, key: str) -> httpx2.Response:
    return await client.post(
        PATH,
        content=body,
        headers={"Idempotency-Key": key, "Content-Type": "application/json"},
    )


async def counts(ctx: AppContext, set_id: str) -> tuple[int, int, int, int]:
    """Rows, tokens, `reserved`, and the sum of `issued` token amounts."""
    async with ctx.engines.read.connect() as conn:
        rows = (await conn.execute(select(func.count()).select_from(payment_requests))).scalar_one()
        tokens = (await conn.execute(select(func.count()).select_from(payment_tokens))).scalar_one()
        reserved, spent = (
            await conn.execute(
                select(mandate_sets.c.reserved, mandate_sets.c.spent).where(
                    mandate_sets.c.id == set_id
                )
            )
        ).one()
        held = (
            await conn.execute(
                select(func.coalesce(func.sum(payment_tokens.c.amount), 0)).where(
                    payment_tokens.c.state == "issued"
                )
            )
        ).scalar_one()
    assert spent == 0
    assert reserved == held  # the ledger invariant (no payments here)
    return int(rows), int(tokens), int(reserved), int(held)


async def test_ten_identical_posts_with_one_key(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    make_confirmed_set: Callable[..., Awaitable[Any]],
) -> None:
    conf = await make_confirmed_set()
    body = body_for(conf)
    key = str(uuid.uuid4())
    answers = await asyncio.gather(*(post(agent_client, body, key) for _ in range(N)))
    assert [a.status_code for a in answers] == [201] * N
    assert all(a.json() == answers[0].json() for a in answers)
    rows, tokens, reserved, _ = await counts(ctx, conf.mandate_set_id)
    assert (rows, tokens, reserved) == (1, 1, 2500)


async def test_ten_posts_for_one_checkout_with_ten_keys(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    make_confirmed_set: Callable[..., Awaitable[Any]],
) -> None:
    conf = await make_confirmed_set()
    body = body_for(conf)
    answers = await asyncio.gather(*(post(agent_client, body, str(uuid.uuid4())) for _ in range(N)))
    statuses = Counter(a.status_code for a in answers)
    assert statuses == {201: 1, 403: N - 1}
    winner = next(a for a in answers if a.status_code == 201).json()["payment_request_id"]
    for answer in answers:
        if answer.status_code == 403:
            assert answer.json()["error"]["code"] == "transaction_replayed"
            assert answer.json()["live_payment_request_id"] == winner
    rows, tokens, reserved, _ = await counts(ctx, conf.mandate_set_id)
    assert (rows, tokens, reserved) == (N, 1, 2500)


async def test_ten_purchases_never_reserve_past_the_budget(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    make_confirmed_set: Callable[..., Awaitable[Any]],
) -> None:
    conf = await make_confirmed_set(amount_max=100, budget_max=100)
    bodies = [body_for(conf, amount=30, checkout_id=f"chk_{n}") for n in range(N)]
    answers = await asyncio.gather(*(post(agent_client, b, str(uuid.uuid4())) for b in bodies))
    statuses = Counter(a.status_code for a in answers)
    assert statuses == {201: 3, 202: 7}, [a.text for a in answers]
    for answer in answers:
        if answer.status_code == 202:
            assert [limit["rule"] for limit in answer.json()["broken_limits"]] == ["payment.budget"]
    rows, tokens, reserved, _ = await counts(ctx, conf.mandate_set_id)
    assert (rows, tokens, reserved) == (N, 3, 90)
