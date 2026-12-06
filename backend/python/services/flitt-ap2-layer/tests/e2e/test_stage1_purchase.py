"""Stage 1, end to end in process: the real mock client drives the real layer [N13, N15(i)].

Hello world, from `backend/python`:
`uv run pytest services/flitt-ap2-layer/tests/e2e/test_stage1_purchase.py -s`
prints the numbered steps of one in-limit purchase.

After each scenario the test (never the mock client, D4 row 20) reads the database:
the ledger invariant of part 02 section 4, the audit chain, and the home page.
"""

import io
from collections.abc import Awaitable, Callable
from typing import Any

import httpx2
import pytest
from sqlalchemy import func, select

from ap2_mandates import receipts
from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db import audit
from flitt_ap2_layer.db.schema import (
    mandate_sets,
    payment_requests,
    payment_tokens,
    payments,
    refunds,
)
from mock_client import output, scenarios
from mock_client.scenarios import World
from mock_client.settings import SHOP_A, SHOP_B

pytestmark = pytest.mark.anyio

Run = Callable[[str], Awaitable[tuple[int, str]]]
PRICE = 8000  # the in-limit checkout: 2 x 40.00 GEL
BUDGET = 20000


async def ledger(ctx: AppContext) -> list[dict[str, Any]]:
    """Assert the ledger invariant for every mandate set; return the sets' numbers.

    `reserved` = issued tokens + `charging` and `needs_review` payments;
    `spent` = amounts of payments ever charged minus `done` refunds (D2 row 23)."""
    numbers = []
    async with ctx.engines.read.connect() as conn:
        for row in (await conn.execute(select(mandate_sets))).all():
            held = (
                await conn.execute(
                    select(func.coalesce(func.sum(payment_tokens.c.amount), 0))
                    .join(
                        payment_requests,
                        payment_requests.c.id == payment_tokens.c.payment_request_id,
                    )
                    .where(payment_requests.c.mandate_set_id == row.id)
                    .where(payment_tokens.c.state == "issued")
                )
            ).scalar_one()
            charging = (
                await conn.execute(
                    select(func.coalesce(func.sum(payments.c.amount), 0))
                    .where(payments.c.mandate_set_id == row.id)
                    .where(payments.c.state.in_(("charging", "needs_review")))
                )
            ).scalar_one()
            charged = (
                await conn.execute(
                    select(func.coalesce(func.sum(payments.c.amount), 0))
                    .where(payments.c.mandate_set_id == row.id)
                    .where(payments.c.state.in_(("charged", "refunded")))
                )
            ).scalar_one()
            refunded = (
                await conn.execute(
                    select(func.coalesce(func.sum(refunds.c.amount), 0))
                    .join(payments, payments.c.id == refunds.c.payment_id)
                    .where(payments.c.mandate_set_id == row.id)
                    .where(refunds.c.state == "done")
                )
            ).scalar_one()
            assert row.reserved == held + charging, (row.id, row.reserved, held, charging)
            assert row.spent == charged - refunded, (row.id, row.spent, charged, refunded)
            numbers.append({"id": row.id, "spent": row.spent, "reserved": row.reserved})
    return numbers


async def audit_verifies(ctx: AppContext) -> int:
    async with ctx.engines.read.connect() as conn:
        check = await audit.verify_chain(conn)
    assert check.ok, check
    return check.count


async def all_payments(ctx: AppContext) -> list[Any]:
    async with ctx.engines.read.connect() as conn:
        return list((await conn.execute(select(payments).order_by(payments.c.created_at))).all())


async def test_in_limit_purchase(
    scenario: Run, layer_ctx: AppContext, layer_client: httpx2.AsyncClient
) -> None:
    code, printed = await scenario("in-limit")

    assert code == 0, printed
    lines = printed.splitlines()
    assert lines[0].startswith("Scenario in-limit: ")
    assert lines[-1] == "Scenario in-limit: passed"
    for words in (
        "list shops",
        "propose limits",
        "allow the limits",
        "wait for the limits",
        "create a checkout at Shop A",
        "close the checkout and payment mandates",
        "request payment, 80.00 GEL at Shop A",
        "allowed, token issued",
        "charge 80.00 GEL",
        "verify the receipt",
        f"read the payment request: {output.PAID}",
    ):
        assert words in printed, words

    # The database, read by the test itself.
    paid = await all_payments(layer_ctx)
    assert [(p.state, p.amount, p.shop_id, p.simulated) for p in paid] == [
        ("charged", PRICE, SHOP_A, 1)
    ]
    jwks = layer_ctx.keys.jwks()["keys"]
    receipt = receipts.verify_receipt(
        paid[0].receipt, [k for k in jwks if k["ap2_role"] == "receipt"]
    )
    assert receipt is not None
    assert await ledger(layer_ctx) == [
        {"id": paid[0].mandate_set_id, "spent": PRICE, "reserved": 0}
    ]
    assert await audit_verifies(layer_ctx) > 0

    # The home page, with the session the person signed in with.
    home = await layer_client.get("/")
    assert home.status_code == 200
    assert output.PAID in home.text
    assert "Shop A" in home.text


async def purchase(w: World, limits: Any, *, shop: str = SHOP_A) -> scenarios.Payment:
    bought = await scenarios.checkout(w, limits, shop, scenarios.IN_LIMIT_LINES)
    payment = await scenarios.request_payment(w, bought)
    await scenarios.charge(w, bought, payment)
    await scenarios.read_result(w, payment, output.PAID)
    return payment


async def test_two_purchases_under_one_limit_set(
    world: tuple[World, io.StringIO], layer_ctx: AppContext
) -> None:
    w, out = world
    await scenarios.list_shops(w)
    limits = await scenarios.set_limits(
        w, amount_max=10000, budget_max=BUDGET, shop_ids=[SHOP_A, SHOP_B]
    )
    await purchase(w, limits)
    assert await ledger(layer_ctx) == [{"id": limits.mandate_set_id, "spent": PRICE, "reserved": 0}]
    await purchase(w, limits)
    assert await ledger(layer_ctx) == [
        {"id": limits.mandate_set_id, "spent": 2 * PRICE, "reserved": 0}
    ]

    # A third one does not fit the 40.00 GEL left: the layer pauses it for the person.
    bought = await scenarios.checkout(w, limits, SHOP_A, scenarios.IN_LIMIT_LINES)
    answer = await w.agent.request_payment(bought)
    assert answer.status_code == 202, answer.body
    [broken] = answer.body["broken_limits"]
    assert broken["rule"] == "payment.budget"
    assert (broken["spent"], broken["remaining"]) == (2 * PRICE, BUDGET - 2 * PRICE)
    assert await ledger(layer_ctx) == [
        {"id": limits.mandate_set_id, "spent": 2 * PRICE, "reserved": 0}
    ]
    assert len(await all_payments(layer_ctx)) == 2
    assert await audit_verifies(layer_ctx) > 0
    print(out.getvalue(), end="")


async def test_shop_b_cannot_charge_shop_a_token(
    world: tuple[World, io.StringIO], layer_ctx: AppContext
) -> None:
    w, _ = world
    await scenarios.list_shops(w)
    limits = await scenarios.set_limits(
        w, amount_max=10000, budget_max=BUDGET, shop_ids=[SHOP_A, SHOP_B]
    )
    bought = await scenarios.checkout(w, limits, SHOP_A, scenarios.IN_LIMIT_LINES)
    payment = await scenarios.request_payment(w, bought)

    outcome = await w.shops[SHOP_B].charge(
        token=payment.token,
        checkout_hash=bought.transaction_id,
        amount=bought.amount,
        currency=bought.currency,
        order_ref="order-wrong-shop",
    )

    assert outcome.kind == "failed"
    assert outcome.error is not None
    assert outcome.error["code"] == "token_wrong_shop"
    assert outcome.error["side_effects"] == "none"
    assert await all_payments(layer_ctx) == []
    async with layer_ctx.engines.read.connect() as conn:
        token_state = (await conn.execute(select(payment_tokens.c.state))).scalar_one()
    assert token_state == "issued"
    assert await ledger(layer_ctx) == [{"id": limits.mandate_set_id, "spent": 0, "reserved": PRICE}]
    assert await audit_verifies(layer_ctx) > 0
