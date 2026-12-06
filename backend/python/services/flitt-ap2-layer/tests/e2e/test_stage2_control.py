"""Stage 2, end to end in process: the other seven mock-client scenarios against the real
layer with simulated Flitt [N13, N15(h)].

`uv run pytest services/flitt-ap2-layer/tests/e2e/test_stage2_control.py -s` prints the
numbered steps of each scenario.

After each scenario the test itself (never the mock client, D4 row 20) reads the
database and asserts the ledger invariant of part 02 section 4 for every mandate set:
`reserved` = issued tokens + `charging` and `needs_review` payments; `spent` = charged
amounts minus `done` refunds. The last tests turn one expected denial off in the layer
and show that the scenario then fails, so the scenarios can notice a broken layer.
"""

import dataclasses
from collections.abc import Awaitable, Callable
from typing import Any

import pytest
from sqlalchemy import func, select
from sqlalchemy.engine import RowMapping

from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db import audit
from flitt_ap2_layer.db.schema import (
    mandate_sets,
    payment_requests,
    payment_tokens,
    payments,
    refunds,
)
from flitt_ap2_layer.services import charges, checks
from mock_client.settings import SHOP_A, SHOP_B

pytestmark = pytest.mark.anyio

Run = Callable[[str], Awaitable[tuple[int, str]]]
PRICE = 8000  # IN_LIMIT_LINES: 2 x 40.00 GEL


async def ledger(ctx: AppContext) -> dict[str, tuple[int, int]]:
    """Assert the ledger invariant for every mandate set; return `{set id: (spent,
    reserved)}`. (The same reading as `test_stage1_purchase.ledger`; test modules here are
    not importable from each other.)"""
    numbers: dict[str, tuple[int, int]] = {}
    async with ctx.engines.read.connect() as conn:
        for row in (await conn.execute(select(mandate_sets))).all():

            async def total(query: Any) -> int:
                return int((await conn.execute(query)).scalar_one())

            issued = await total(
                select(func.coalesce(func.sum(payment_tokens.c.amount), 0))
                .join(
                    payment_requests,
                    payment_requests.c.id == payment_tokens.c.payment_request_id,
                )
                .where(payment_requests.c.mandate_set_id == row.id)
                .where(payment_tokens.c.state == "issued")
            )
            held = await total(
                select(func.coalesce(func.sum(payments.c.amount), 0))
                .where(payments.c.mandate_set_id == row.id)
                .where(payments.c.state.in_(("charging", "needs_review")))
            )
            charged = await total(
                select(func.coalesce(func.sum(payments.c.amount), 0))
                .where(payments.c.mandate_set_id == row.id)
                .where(payments.c.state.in_(("charged", "refunded")))
            )
            refunded = await total(
                select(func.coalesce(func.sum(refunds.c.amount), 0))
                .join(payments, payments.c.id == refunds.c.payment_id)
                .where(payments.c.mandate_set_id == row.id)
                .where(refunds.c.state == "done")
            )
            assert row.reserved == issued + held, (row.id, row.reserved, issued, held)
            assert row.spent == charged - refunded, (row.id, row.spent, charged, refunded)
            numbers[row.id] = (row.spent, row.reserved)
    return numbers


async def rows(ctx: AppContext, table: Any) -> list[RowMapping]:
    async with ctx.engines.read.connect() as conn:
        return list((await conn.execute(select(table).order_by(table.c.created_at))).mappings())


async def passes(scenario: Run, name: str, ctx: AppContext) -> str:
    """Run one scenario; it must pass and end with the audit read; the audit chain and
    the ledger invariant must hold in the database."""
    code, printed = await scenario(name)
    assert code == 0, printed
    lines = printed.splitlines()
    assert lines[0].startswith(f"Scenario {name}: ")
    assert lines[-1] == f"Scenario {name}: passed"
    assert "person to layer: read the audit log: chain verified: yes" in lines[-3]
    async with ctx.engines.read.connect() as conn:
        assert (await audit.verify_chain(conn)).ok
    return printed


async def test_over_budget_approval(scenario: Run, layer_ctx: AppContext) -> None:
    printed = await passes(scenario, "over-budget-approval", layer_ctx)
    assert "waiting for your approval, broken: payment.budget" in printed
    assert "person to layer: approve the purchase: approved" in printed
    [request] = await rows(layer_ctx, payment_requests)
    assert request["state"] == "approved"
    assert request["approval_mandate"]
    [paid] = await rows(layer_ctx, payments)
    assert (paid["state"], paid["amount"]) == ("charged", PRICE)
    # Approved over the 50.00 GEL budget: spent goes past it by this purchase's excess.
    assert await ledger(layer_ctx) == {paid["mandate_set_id"]: (PRICE, 0)}


async def test_wrong_agent_key(scenario: Run, layer_ctx: AppContext) -> None:
    printed = await passes(scenario, "wrong-agent-key", layer_ctx)
    assert "blocked: mandate_invalid_signature, rule agent.key_mismatch" in printed
    denied, allowed = await rows(layer_ctx, payment_requests)
    assert (denied["state"], denied["deny_code"], denied["deny_rule"]) == (
        "denied",
        "mandate_invalid_signature",
        "agent.key_mismatch",
    )
    assert denied["agent_kid"] != allowed["agent_kid"]
    assert allowed["state"] == "allowed"
    # The denied request reserved nothing: the first agent then spent the whole budget.
    [paid] = await rows(layer_ctx, payments)
    assert await ledger(layer_ctx) == {paid["mandate_set_id"]: (PRICE, 0)}


async def test_replay(scenario: Run, layer_ctx: AppContext) -> None:
    printed = await passes(scenario, "replay", layer_ctx)
    assert "send the same request again" in printed and "the same answer back" in printed
    assert "blocked: transaction_replayed" in printed
    requests = await rows(layer_ctx, payment_requests)
    assert [r["state"] for r in requests] == ["allowed", "denied"]
    assert requests[1]["deny_code"] == "transaction_replayed"
    async with layer_ctx.engines.read.connect() as conn:
        tokens = (await conn.execute(select(func.count()).select_from(payment_tokens))).scalar()
    assert tokens == 1
    [paid] = await rows(layer_ctx, payments)
    assert await ledger(layer_ctx) == {paid["mandate_set_id"]: (PRICE, 0)}


async def test_reused_token(scenario: Run, layer_ctx: AppContext) -> None:
    printed = await passes(scenario, "reused-token", layer_ctx)
    assert "not charged again" in printed
    assert "refused: token_wrong_shop" in printed
    [paid] = await rows(layer_ctx, payments)
    assert (paid["state"], paid["shop_id"]) == ("charged", SHOP_A)
    assert await ledger(layer_ctx) == {paid["mandate_set_id"]: (PRICE, 0)}


async def test_decline(scenario: Run, layer_ctx: AppContext) -> None:
    printed = await passes(scenario, "decline", layer_ctx)
    assert "arm the decline switch on /demo: armed for the next charge" in printed
    assert "Declined by the bank (Simulated decline (demo switch)); the order is failed" in printed
    declined, paid = await rows(layer_ctx, payments)
    assert (declined["state"], declined["simulated"]) == ("declined", 1)
    assert paid["state"] == "charged"
    assert await ledger(layer_ctx) == {paid["mandate_set_id"]: (PRICE, 0)}


async def test_refund(scenario: Run, layer_ctx: AppContext) -> None:
    printed = await passes(scenario, "refund", layer_ctx)
    assert "refund part, 30.00 GEL: Partly refunded" in printed
    assert "refund the rest, 50.00 GEL: Refunded" in printed
    refunded, paid = await rows(layer_ctx, payments)
    assert (refunded["state"], refunded["refunded"]) == ("refunded", PRICE)
    assert paid["state"] == "charged"
    done = await rows(layer_ctx, refunds)
    assert [(r["state"], r["amount"]) for r in done] == [("done", 3000), ("done", 5000)]
    assert await ledger(layer_ctx) == {paid["mandate_set_id"]: (PRICE, 0)}


async def test_two_shops(scenario: Run, layer_ctx: AppContext) -> None:
    printed = await passes(scenario, "two-shops", layer_ctx)
    assert "spent 160.00 GEL at both shops, 40.00 GEL left" in printed
    paid = await rows(layer_ctx, payments)
    assert [(p["shop_id"], p["state"]) for p in paid] == [(SHOP_A, "charged"), (SHOP_B, "charged")]
    assert len({p["mandate_set_id"] for p in paid}) == 1
    requests = await rows(layer_ctx, payment_requests)
    assert requests[-1]["state"] == "refused"
    assert await ledger(layer_ctx) == {paid[0]["mandate_set_id"]: (2 * PRICE, 0)}


# The scenarios notice a layer that stops denying.


async def fails(scenario: Run, name: str, ctx: AppContext) -> str:
    code, printed = await scenario(name)
    assert code == 1, printed
    assert printed.splitlines()[-1] == f"Scenario {name}: failed"
    await ledger(ctx)
    return printed


async def test_wrong_agent_key_notices_a_missing_key_tie(
    scenario: Run, layer_ctx: AppContext, monkeypatch: pytest.MonkeyPatch
) -> None:
    monkeypatch.setattr(checks, "row_04_key_tie", lambda _st: None)
    printed = await fails(scenario, "wrong-agent-key", layer_ctx)
    assert "expected mandate_invalid_signature (agent.key_mismatch)" in printed


async def test_reused_token_notices_a_missing_shop_check(
    scenario: Run, layer_ctx: AppContext, monkeypatch: pytest.MonkeyPatch
) -> None:
    refusal = charges._refusal  # noqa: SLF001 - the shop check under test

    async def without_shop_check(conn: Any, shop: Any, request: Any, token_id: str, now: int):  # noqa: ANN202
        token = (
            await conn.execute(select(payment_tokens).where(payment_tokens.c.id == token_id))
        ).first()
        owner = dataclasses.replace(shop, id=token.shop_id) if token else shop
        return await refusal(conn, owner, request, token_id, now)

    monkeypatch.setattr(charges, "_refusal", without_shop_check)
    printed = await fails(scenario, "reused-token", layer_ctx)
    assert "expected token_wrong_shop, got paid" in printed


async def test_decline_notices_a_switch_that_does_nothing(
    scenario: Run, layer_ctx: AppContext, monkeypatch: pytest.MonkeyPatch
) -> None:
    async def never(_conn: Any) -> bool:
        return False

    monkeypatch.setattr(charges, "_take_decline_switch", never)
    printed = await fails(scenario, "decline", layer_ctx)
    assert "expected a decline, got paid" in printed
