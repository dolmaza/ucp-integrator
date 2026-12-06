"""The `/demo` decline switch on the charge path (T22; part 02 6.1 step 3, part 03 10.6,
D2 row 26): armed through the page, the next charge of any shop is declined without a
Flitt call, labelled simulated, its reservation released, the switch off afterwards and
an audit entry written; under concurrency exactly one charge takes it."""

import asyncio
import json
import re
from collections.abc import Awaitable, Callable
from typing import Any

import httpx2
import pytest
from sqlalchemy import select

from flitt_ap2_layer.context import AppContext, get_context
from flitt_ap2_layer.db.schema import (
    audit_log,
    cards,
    flags,
    mandate_sets,
    payment_requests,
    payments,
)
from flitt_ap2_layer.flitt.models import SIMULATED_DECLINE_REASON

pytestmark = pytest.mark.anyio

AUTH_A = {"Authorization": "Bearer dev-shop-a-key-not-a-secret"}
AUTH_B = {"Authorization": "Bearer dev-shop-b-key-not-a-secret"}
SHOP_B = "mock-gateway-b.localhost"

Issue = Callable[..., Awaitable[Any]]
Card = Callable[..., Awaitable[str]]
Ledger = Callable[[AppContext], Awaitable[None]]


def _csrf(html: str) -> str:
    found = re.search(r'name="csrf_token" value="([^"]*)"', html)
    assert found is not None
    return found.group(1)


async def arm(client: httpx2.AsyncClient) -> None:
    """Sign in and arm the switch through `/demo`, as a person would."""
    login = await client.get("/login")
    form = {"csrf_token": _csrf(login.text), "name": "demo", "password": "demo-password"}
    assert (await client.post("/login", data=form)).status_code == 303
    csrf = _csrf((await client.get("/demo")).text)
    answer = await client.post("/demo", data={"csrf_token": csrf, "armed": "1"})
    assert answer.status_code == 303


async def _flag(ctx: AppContext) -> str | None:
    async with ctx.engines.read.connect() as conn:
        return (
            await conn.execute(select(flags.c.value).where(flags.c.name == "decline_next"))
        ).scalar_one_or_none()


async def _payment(ctx: AppContext, token_id: str) -> dict[str, Any]:
    async with ctx.engines.read.connect() as conn:
        row = (
            (await conn.execute(select(payments).where(payments.c.token_id == token_id)))
            .mappings()
            .one()
        )
    return dict(row)


async def test_armed_switch_declines_one_charge_without_flitt(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issue: Issue,
    card: Card,
    fake_flitt: Any,
    ledger: Ledger,
) -> None:
    card_id = await card(shop_ctx)
    first = await issue(shop_ctx, card_id=card_id, shop_id=SHOP_B)
    second = await issue(shop_ctx, card_id=card_id)
    await arm(shop_client)
    assert await _flag(shop_ctx) == "1"

    answer = await shop_client.post("/shop/v1/charges", headers=AUTH_B, json=first.body())
    assert answer.status_code == 402
    body = answer.json()
    assert body["error"]["code"] == "charge_declined"
    assert body["decline_reason"] == SIMULATED_DECLINE_REASON
    assert body["simulated"] is True
    assert fake_flitt.calls == []  # no Flitt call at all
    row = await _payment(shop_ctx, first.token_id)
    assert row["state"] == "declined"
    assert row["decline_reason"] == SIMULATED_DECLINE_REASON
    assert row["simulated"] == 1
    assert await _flag(shop_ctx) == "0"
    async with shop_ctx.engines.read.connect() as conn:
        ms = (
            await conn.execute(
                select(mandate_sets).where(mandate_sets.c.id == first.mandate_set_id)
            )
        ).one()
        live = (
            await conn.execute(
                select(payment_requests.c.live).where(
                    payment_requests.c.id == first.payment_request_id
                )
            )
        ).scalar_one()
        entry = (
            await conn.execute(
                select(audit_log).where(
                    audit_log.c.action == "payment_declined", audit_log.c.subject == row["id"]
                )
            )
        ).one()
    assert ms.reserved == 0 and ms.spent == 0
    assert live == 0
    detail = json.loads(entry.detail)
    assert detail["decline_reason"] == SIMULATED_DECLINE_REASON
    assert detail["simulated"] is True
    await ledger(shop_ctx)

    # A repeat replays the 402 without a Flitt call.
    again = await shop_client.post("/shop/v1/charges", headers=AUTH_B, json=first.body())
    assert again.status_code == 402 and fake_flitt.calls == []

    # The next charge goes through to Flitt.
    answer = await shop_client.post("/shop/v1/charges", headers=AUTH_A, json=second.body())
    assert answer.status_code == 200, answer.text
    assert fake_flitt.charges() == 1
    assert (await _payment(shop_ctx, second.token_id))["state"] == "charged"
    await ledger(shop_ctx)


async def test_card_check_comes_before_the_switch(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issue: Issue,
    card: Card,
    fake_flitt: Any,
    ledger: Ledger,
) -> None:
    """D2 row 26: a replaced card declines with `card_replaced` and leaves the switch armed."""
    old = await card(shop_ctx)
    issued = await issue(shop_ctx, card_id=old)
    async with shop_ctx.engines.write.begin() as conn:
        await conn.execute(cards.update().where(cards.c.id == old).values(state="expired"))
    await arm(shop_client)
    answer = await shop_client.post("/shop/v1/charges", headers=AUTH_A, json=issued.body())
    assert answer.status_code == 402
    assert answer.json()["decline_reason"] == "card_replaced"
    assert await _flag(shop_ctx) == "1"
    assert fake_flitt.calls == []
    await ledger(shop_ctx)


async def test_ten_concurrent_charges_decline_exactly_one(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issue: Issue,
    card: Card,
    fake_flitt: Any,
    ledger: Ledger,
) -> None:
    card_id = await card(shop_ctx)
    tokens = [await issue(shop_ctx, card_id=card_id) for _ in range(10)]
    await arm(shop_client)
    answers = await asyncio.gather(
        *(shop_client.post("/shop/v1/charges", headers=AUTH_A, json=t.body()) for t in tokens)
    )
    codes = sorted(a.status_code for a in answers)
    assert codes == [200] * 9 + [402], [a.text for a in answers]
    declined = [a.json() for a in answers if a.status_code == 402]
    assert declined[0]["decline_reason"] == SIMULATED_DECLINE_REASON
    assert fake_flitt.charges() == 9
    assert await _flag(shop_ctx) == "0"
    await ledger(shop_ctx)


async def test_switch_applies_in_simulated_charge_mode(
    sim_client: httpx2.AsyncClient,
    issue: Issue,
    card: Card,
    ledger: Ledger,
    sim_app: Any,
) -> None:
    ctx = get_context(sim_app)
    issued = await issue(ctx, card_id=await card(ctx, simulated=True))
    await arm(sim_client)
    answer = await sim_client.post("/shop/v1/charges", headers=AUTH_A, json=issued.body())
    assert answer.status_code == 402
    assert answer.json()["decline_reason"] == SIMULATED_DECLINE_REASON
    assert await _flag(ctx) == "0"
    await ledger(ctx)
