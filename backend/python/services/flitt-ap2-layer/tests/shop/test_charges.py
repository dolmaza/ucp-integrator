"""Shop-door charge and payment status: every outcome with its status, body, payment row,
ledger numbers and audit entry; repeats, concurrency, deadline, disconnect, no secrets."""

import asyncio
import json
from collections.abc import Awaitable, Callable
from typing import Any

import httpx2
import pytest
from fastapi import FastAPI
from sqlalchemy import select, update

from ap2_mandates.receipts import PaymentReceipt, reference_of, verify_receipt
from flitt_ap2_layer.context import AppContext, get_context
from flitt_ap2_layer.db.schema import (
    audit_log,
    cards,
    mandate_sets,
    payment_requests,
    payment_tokens,
    payments,
)
from flitt_ap2_layer.flitt.models import SIMULATED_DECLINE_REASON
from flitt_ap2_layer.flitt.simulated import SimulatedFlitt
from flitt_ap2_layer.flitt.wiring import gateways
from flitt_ap2_layer.services import charges as charge_service

pytestmark = pytest.mark.anyio

AUTH_A = {"Authorization": "Bearer dev-shop-a-key-not-a-secret"}
AUTH_B = {"Authorization": "Bearer dev-shop-b-key-not-a-secret"}
RECTOKEN = "rt-secret-9f8e7d6c5b4a39281706f5e4d3c2b1a0"
SHOP_B = "mock-gateway-b.localhost"

Issue = Callable[..., Awaitable[Any]]
Card = Callable[..., Awaitable[str]]
Ledger = Callable[[AppContext], Awaitable[None]]


async def _charge(client: httpx2.AsyncClient, issued: Any, **changes: Any) -> httpx2.Response:
    return await client.post("/shop/v1/charges", headers=AUTH_A, json=issued.body(**changes))


async def _payment(ctx: AppContext, token_id: str) -> dict[str, Any] | None:
    async with ctx.engines.read.connect() as conn:
        row = (
            (await conn.execute(select(payments).where(payments.c.token_id == token_id)))
            .mappings()
            .first()
        )
    return None if row is None else dict(row)


async def _set(ctx: AppContext, ms_id: str) -> dict[str, Any]:
    async with ctx.engines.read.connect() as conn:
        row = (
            (await conn.execute(select(mandate_sets).where(mandate_sets.c.id == ms_id)))
            .mappings()
            .one()
        )
    return dict(row)


async def _live(ctx: AppContext, pr_id: str) -> int:
    async with ctx.engines.read.connect() as conn:
        stmt = select(payment_requests.c.live).where(payment_requests.c.id == pr_id)
        return int((await conn.execute(stmt)).scalar_one())


async def _token(ctx: AppContext, token_id: str) -> dict[str, Any]:
    async with ctx.engines.read.connect() as conn:
        row = (
            (await conn.execute(select(payment_tokens).where(payment_tokens.c.id == token_id)))
            .mappings()
            .one()
        )
    return dict(row)


async def _audit(ctx: AppContext, payment_id: str) -> list[dict[str, Any]]:
    async with ctx.engines.read.connect() as conn:
        rows = (
            (
                await conn.execute(
                    select(audit_log)
                    .where(audit_log.c.subject == payment_id)
                    .order_by(audit_log.c.seq)
                )
            )
            .mappings()
            .all()
        )
    return [{**row, "detail": json.loads(row["detail"])} for row in rows]


async def _receipt(client: httpx2.AsyncClient, receipt: str) -> PaymentReceipt:
    jwks = (await client.get("/.well-known/jwks.json")).json()["keys"]
    receipt_keys = [k for k in jwks if k["ap2_role"] == "receipt"]
    consent_keys = [k for k in jwks if k["ap2_role"] == "consent"]
    with pytest.raises(ValueError):
        verify_receipt(receipt, consent_keys)
    claims = verify_receipt(receipt, receipt_keys)
    assert isinstance(claims, PaymentReceipt)
    return claims


async def _wait_state(ctx: AppContext, token_id: str, state: str) -> dict[str, Any]:
    for _ in range(200):
        row = await _payment(ctx, token_id)
        if row is not None and row["state"] == state:
            return row
        await asyncio.sleep(0.02)
    raise AssertionError(f"payment never reached {state}")


# ---------------------------------------------------------------------------
# Outcomes
# ---------------------------------------------------------------------------


async def test_approved_charge_is_200_with_a_receipt(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issued: Any,
    fake_flitt: Any,
    ledger: Ledger,
) -> None:
    answer = await _charge(shop_client, issued)
    assert answer.status_code == 200
    body = answer.json()
    assert set(body) == {"payment_id", "status", "receipt", "simulated"}
    assert body["status"] == "charged"
    assert body["simulated"] is False

    row = await _payment(shop_ctx, issued.token_id)
    assert row is not None
    assert row["state"] == "charged"
    assert row["id"] == body["payment_id"]
    assert row["flitt_payment_id"] == "908070"
    assert row["rrn"] == "123456789012"
    assert row["receipt"] == body["receipt"]
    assert row["flitt_order_id"].startswith("gaia26-pay-")
    assert row["shop_order_ref"] == "order-1042"
    assert row["card_id"] == issued.card_id

    sent = dict(fake_flitt.calls)["/api/recurring"]
    assert sent["rectoken"] == RECTOKEN
    assert sent["order_id"] == row["flitt_order_id"]
    assert sent["amount"] == issued.amount
    assert fake_flitt.paths() == ["/api/recurring"]

    ms = await _set(shop_ctx, issued.mandate_set_id)
    assert (ms["reserved"], ms["spent"]) == (0, issued.amount)
    assert await _live(shop_ctx, issued.payment_request_id) == 1
    token = await _token(shop_ctx, issued.token_id)
    assert token["state"] == "redeemed"
    assert token["token_clear"] is None
    await ledger(shop_ctx)

    claims = await _receipt(shop_client, body["receipt"])
    assert claims.status == "Success"
    assert claims.reference == issued.reference
    assert claims.payment_id == claims.jti == body["payment_id"]
    assert claims.psp_confirmation_id == "908070"
    assert claims.network_confirmation_id == "123456789012"
    assert (claims.amount, claims.currency) == (issued.amount, "GEL")
    assert claims.transaction_id == issued.checkout_hash
    assert claims.payee_id == "mock-gateway-a.localhost"
    assert claims.iss == shop_ctx.settings.ap2_issuer
    assert claims.simulated is False

    entries = await _audit(shop_ctx, body["payment_id"])
    assert [e["action"] for e in entries] == ["charge_started", "payment_charged"]
    assert entries[0]["actor"] == "shop:mock-gateway-a.localhost"
    assert entries[0]["detail"]["token"] == issued.token[:8]
    assert entries[1]["decision"] == "charged"
    assert entries[1]["detail"]["receipt_id"] == body["payment_id"]


async def test_simulated_charge_is_200_and_marked_simulated(
    sim_client: httpx2.AsyncClient, sim_app: FastAPI, issue: Issue, card: Card, ledger: Ledger
) -> None:
    ctx = get_context(sim_app)
    issued = await issue(ctx, card_id=await card(ctx, simulated=True))
    answer = await _charge(sim_client, issued)
    assert answer.status_code == 200
    assert answer.json()["simulated"] is True
    row = await _payment(ctx, issued.token_id)
    assert row is not None and row["simulated"] == 1
    assert row["flitt_payment_id"].startswith("sim_")
    claims = await _receipt(sim_client, answer.json()["receipt"])
    assert claims.simulated is True
    entries = await _audit(ctx, row["id"])
    assert entries[-1]["detail"]["simulated"] is True
    await ledger(ctx)


async def test_approval_path_reference_is_the_approval_mandate(
    shop_client: httpx2.AsyncClient, shop_ctx: AppContext, issue: Issue, card: Card
) -> None:
    approval = "eyJhbGciOiJFUzI1NiJ9.eyJ4IjoxfQ.c2ln~WyJzIiwiYSIsMV0~"
    issued = await issue(shop_ctx, card_id=await card(shop_ctx), approval_mandate=approval)
    answer = await _charge(shop_client, issued)
    assert answer.status_code == 200
    claims = await _receipt(shop_client, answer.json()["receipt"])
    assert claims.reference == reference_of(approval)


async def _assert_declined(
    ctx: AppContext, issued: Any, reason: str, ledger: Ledger
) -> dict[str, Any]:
    row = await _payment(ctx, issued.token_id)
    assert row is not None
    assert row["state"] == "declined"
    assert row["decline_reason"] == reason
    assert row["receipt"] is None
    ms = await _set(ctx, issued.mandate_set_id)
    assert (ms["reserved"], ms["spent"]) == (0, 0)
    assert await _live(ctx, issued.payment_request_id) == 0
    entries = await _audit(ctx, row["id"])
    assert entries[-1]["action"] == "payment_declined"
    assert entries[-1]["detail"]["decline_reason"] == reason
    await ledger(ctx)
    return row


async def test_flitt_decline_is_402(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issued: Any,
    fake_flitt: Any,
    ledger: Ledger,
) -> None:
    fake_flitt.charge = "declined"
    answer = await _charge(shop_client, issued)
    assert answer.status_code == 402
    body = answer.json()
    assert body["error"]["code"] == "charge_declined"
    assert body["error"]["side_effects"] == "none"
    assert body["decline_reason"] == "declined"
    assert body["simulated"] is False
    row = await _assert_declined(shop_ctx, issued, "declined", ledger)
    assert body["payment_id"] == row["id"]
    assert fake_flitt.paths() == ["/api/recurring"]


async def test_decline_switch_of_the_simulated_gateway(
    sim_client: httpx2.AsyncClient, sim_app: FastAPI, issue: Issue, card: Card, ledger: Ledger
) -> None:
    ctx = get_context(sim_app)
    issued = await issue(ctx, card_id=await card(ctx, simulated=True))
    simulated = gateways(ctx).simulated
    assert isinstance(simulated, SimulatedFlitt)
    simulated.arm_decline()
    answer = await _charge(sim_client, issued)
    assert answer.status_code == 402
    assert answer.json()["decline_reason"] == SIMULATED_DECLINE_REASON
    assert answer.json()["simulated"] is True
    row = await _assert_declined(ctx, issued, SIMULATED_DECLINE_REASON, ledger)
    assert row["simulated"] == 1


async def test_flitt_rejection_is_502_psp_error(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issued: Any,
    fake_flitt: Any,
    ledger: Ledger,
) -> None:
    fake_flitt.charge = "rejected"
    answer = await _charge(shop_client, issued)
    assert answer.status_code == 502
    body = answer.json()
    assert body["error"]["code"] == "psp_error"
    assert body["error"]["side_effects"] == "none"
    assert body["psp_code"] == "1013"
    await _assert_declined(shop_ctx, issued, "psp_rejected:1013", ledger)
    assert shop_ctx.health.flitt_last_error == "FlittRejected"
    assert fake_flitt.paths() == ["/api/recurring"]


async def test_refused_connection_is_502_psp_unavailable(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issued: Any,
    fake_flitt: Any,
    ledger: Ledger,
) -> None:
    fake_flitt.charge = "refused"
    answer = await _charge(shop_client, issued)
    assert answer.status_code == 502
    body = answer.json()
    assert body["error"]["code"] == "psp_unavailable"
    assert body["error"]["side_effects"] == "none"
    await _assert_declined(shop_ctx, issued, "psp_unavailable", ledger)
    assert shop_ctx.health.flitt_last_error == "FlittUnreachable"
    assert fake_flitt.paths() == ["/api/recurring"]


async def test_read_timeout_then_status_approved_is_200(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issued: Any,
    fake_flitt: Any,
    ledger: Ledger,
) -> None:
    fake_flitt.charge = "timeout"
    fake_flitt.status = "approved"
    answer = await _charge(shop_client, issued)
    assert answer.status_code == 200
    assert fake_flitt.paths() == ["/api/recurring", "/api/status/order_id"]
    row = await _payment(shop_ctx, issued.token_id)
    assert row is not None and row["state"] == "charged"
    assert shop_ctx.health.flitt_last_error == "FlittUnknown"
    await ledger(shop_ctx)


async def _assert_needs_review(
    answer: httpx2.Response, ctx: AppContext, issued: Any, ledger: Ledger
) -> dict[str, Any]:
    assert answer.status_code == 202
    body = answer.json()
    assert answer.headers["Retry-After"] == "2"
    row = await _payment(ctx, issued.token_id)
    assert row is not None
    assert body == {
        "status": "needs_review",
        "payment_id": row["id"],
        "status_url": f"/shop/v1/payments/{row['id']}",
    }
    assert row["state"] == "needs_review"
    ms = await _set(ctx, issued.mandate_set_id)
    assert (ms["reserved"], ms["spent"]) == (issued.amount, 0)
    assert await _live(ctx, issued.payment_request_id) == 1
    entries = await _audit(ctx, row["id"])
    assert entries[-1]["action"] == "payment_needs_review"
    await ledger(ctx)
    return row


async def test_order_not_found_soon_after_sending_stays_needs_review(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issued: Any,
    fake_flitt: Any,
    ledger: Ledger,
) -> None:
    fake_flitt.charge = "timeout"
    fake_flitt.status = "not_found"
    answer = await _charge(shop_client, issued)
    await _assert_needs_review(answer, shop_ctx, issued, ledger)


async def test_order_not_found_30_s_after_sending_declines(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issued: Any,
    fake_flitt: Any,
    clock: Any,
    ledger: Ledger,
) -> None:
    fake_flitt.charge = "timeout"
    fake_flitt.status = "not_found"
    original = fake_flitt.handle

    async def slow_clock(request: httpx2.Request) -> httpx2.Response:
        if request.url.path == "/api/recurring":
            clock.advance(30)
        return await original(request)

    fake_flitt.transport.handler = slow_clock
    answer = await _charge(shop_client, issued)
    assert answer.status_code == 402
    assert answer.json()["decline_reason"] == "psp_not_reached"
    await _assert_declined(shop_ctx, issued, "psp_not_reached", ledger)


@pytest.mark.parametrize(
    ("charge", "status"), [("timeout", "timeout"), ("processing", "processing")]
)
async def test_unclear_answers_give_needs_review(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issued: Any,
    fake_flitt: Any,
    ledger: Ledger,
    charge: str,
    status: str,
) -> None:
    fake_flitt.charge = charge
    fake_flitt.status = status
    answer = await _charge(shop_client, issued)
    await _assert_needs_review(answer, shop_ctx, issued, ledger)
    assert fake_flitt.paths() == ["/api/recurring", "/api/status/order_id"]


@pytest.mark.parametrize("kind", ["other_amount", "other_order"])
async def test_answer_with_another_amount_or_order_is_needs_review(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issued: Any,
    fake_flitt: Any,
    ledger: Ledger,
    capsys: pytest.CaptureFixture[str],
    kind: str,
) -> None:
    fake_flitt.charge = kind
    answer = await _charge(shop_client, issued)
    row = await _assert_needs_review(answer, shop_ctx, issued, ledger)
    assert row["receipt"] is None
    assert fake_flitt.paths() == ["/api/recurring"]
    lines = [
        json.loads(line) for line in capsys.readouterr().err.splitlines() if line.startswith("{")
    ]
    mismatches = [line for line in lines if line.get("event") == "charge_answer_mismatch"]
    assert len(mismatches) == 1
    assert mismatches[0]["level"] == "error"
    assert mismatches[0]["mismatch"] == ("amount" if kind == "other_amount" else "order_id")


async def test_card_replaced_between_issue_and_charge_is_402(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issued: Any,
    fake_flitt: Any,
    card: Card,
    ledger: Ledger,
) -> None:
    async with shop_ctx.engines.write.begin() as conn:
        await conn.execute(
            update(cards).where(cards.c.id == issued.card_id).values(state="expired")
        )
    await card(shop_ctx)  # the new saved card is not the token's
    answer = await _charge(shop_client, issued)
    assert answer.status_code == 402
    assert answer.json()["decline_reason"] == "card_replaced"
    await _assert_declined(shop_ctx, issued, "card_replaced", ledger)
    assert fake_flitt.calls == []


# ---------------------------------------------------------------------------
# Refusals before any charge
# ---------------------------------------------------------------------------


async def test_token_of_shop_a_presented_by_shop_b_is_403(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issued: Any,
    fake_flitt: Any,
    ledger: Ledger,
) -> None:
    answer = await shop_client.post("/shop/v1/charges", headers=AUTH_B, json=issued.body())
    assert answer.status_code == 403
    assert answer.json()["error"]["code"] == "token_wrong_shop"
    assert (await _token(shop_ctx, issued.token_id))["state"] == "issued"
    assert fake_flitt.calls == []
    await ledger(shop_ctx)
    # Shop A can still charge it.
    assert (await _charge(shop_client, issued)).status_code == 200


async def test_expired_token_is_410(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issued: Any,
    fake_flitt: Any,
    clock: Any,
) -> None:
    clock.advance(600)
    answer = await _charge(shop_client, issued)
    assert answer.status_code == 410
    assert answer.json()["error"]["code"] == "token_expired"
    assert fake_flitt.calls == []


async def test_released_token_is_409(
    shop_client: httpx2.AsyncClient, shop_ctx: AppContext, issued: Any, fake_flitt: Any
) -> None:
    async with shop_ctx.engines.write.begin() as conn:
        await conn.execute(
            update(payment_tokens)
            .where(payment_tokens.c.id == issued.token_id)
            .values(state="released", token_clear=None)
        )
    answer = await _charge(shop_client, issued)
    assert answer.status_code == 409
    assert answer.json()["error"]["code"] == "token_released"
    assert fake_flitt.calls == []


async def test_unknown_token_is_404(shop_client: httpx2.AsyncClient, issued: Any) -> None:
    answer = await _charge(shop_client, issued, token="ap2t_not-a-token")
    assert answer.status_code == 404
    assert answer.json()["error"]["code"] == "token_unknown"


async def test_checkout_and_amount_mismatch_are_409(
    shop_client: httpx2.AsyncClient, issued: Any, fake_flitt: Any
) -> None:
    answer = await _charge(shop_client, issued, checkout_hash="another-hash")
    assert answer.status_code == 409
    assert answer.json()["error"]["code"] == "checkout_mismatch"

    answer = await _charge(shop_client, issued, amount=80)
    assert answer.status_code == 409
    error = answer.json()["error"]
    assert error["code"] == "amount_mismatch"
    assert "8000 minor units of GEL" in error["message"]
    assert "80 minor units" in error["message"]

    answer = await _charge(shop_client, issued, currency="USD")
    assert answer.json()["error"]["code"] == "amount_mismatch"
    assert fake_flitt.calls == []


async def test_missing_field_is_422(shop_client: httpx2.AsyncClient, issued: Any) -> None:
    body = issued.body()
    del body["shop_order_ref"]
    answer = await shop_client.post("/shop/v1/charges", headers=AUTH_A, json=body)
    assert answer.status_code == 422
    assert answer.json()["error"]["rule"] == "shop_order_ref"


# ---------------------------------------------------------------------------
# Repeats and concurrency
# ---------------------------------------------------------------------------


@pytest.mark.parametrize(
    ("charge", "status_code"),
    [("approved", 200), ("declined", 402), ("rejected", 502), ("processing", 202)],
)
async def test_same_token_twice_replays_without_a_second_charge(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issued: Any,
    fake_flitt: Any,
    ledger: Ledger,
    charge: str,
    status_code: int,
) -> None:
    fake_flitt.charge = charge
    fake_flitt.status = "processing"
    first = await _charge(shop_client, issued)
    second = await _charge(shop_client, issued, shop_order_ref="order-1042-again")
    assert first.status_code == second.status_code == status_code
    strip = lambda b: {k: v for k, v in b.items() if k != "error"}  # noqa: E731
    assert strip(first.json()) == strip(second.json())
    if "error" in first.json():
        assert first.json()["error"]["code"] == second.json()["error"]["code"]
    assert fake_flitt.charges() == 1
    await ledger(shop_ctx)


async def test_repeat_with_another_amount_after_redeem_is_409(
    shop_client: httpx2.AsyncClient, issued: Any, fake_flitt: Any
) -> None:
    assert (await _charge(shop_client, issued)).status_code == 200
    answer = await _charge(shop_client, issued, amount=issued.amount + 1)
    assert answer.status_code == 409
    assert answer.json()["error"]["code"] == "amount_mismatch"
    assert fake_flitt.charges() == 1


async def test_ten_concurrent_charges_with_one_token_make_one_flitt_call(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issued: Any,
    fake_flitt: Any,
    ledger: Ledger,
) -> None:
    fake_flitt.charge_gate = asyncio.Event()
    tasks = [asyncio.create_task(_charge(shop_client, issued)) for _ in range(10)]
    await asyncio.wait_for(fake_flitt.charge_seen.wait(), 5)
    await asyncio.sleep(0.2)
    fake_flitt.charge_gate.set()
    answers = await asyncio.gather(*tasks)
    codes = sorted(a.status_code for a in answers)
    assert codes.count(200) >= 1
    assert codes.count(409) >= 1
    assert set(codes) <= {200, 409}
    for answer in answers:
        if answer.status_code == 409:
            error = answer.json()["error"]
            assert error["code"] == "charge_in_progress"
            assert error["side_effects"] == "unknown"
            assert answer.headers["Retry-After"] == "2"
    assert len({a.json()["payment_id"] for a in answers}) == 1
    assert fake_flitt.charges() == 1
    await ledger(shop_ctx)


# ---------------------------------------------------------------------------
# Deadline and disconnect
# ---------------------------------------------------------------------------


async def test_deadline_answers_202_and_the_charge_still_finalizes(
    make_app: Callable[..., Awaitable[FastAPI]],
    shop_settings: Callable[..., Any],
    fake_flitt: Any,
    issue: Issue,
    card: Card,
    ledger: Ledger,
) -> None:
    app = await make_app(shop_settings(charge_deadline_seconds=1), transport=fake_flitt.transport)
    ctx = get_context(app)
    issued = await issue(ctx, card_id=await card(ctx))
    fake_flitt.charge_gate = asyncio.Event()
    transport = httpx2.ASGITransport(app=app, raise_app_exceptions=False)
    async with httpx2.AsyncClient(transport=transport, base_url="http://localhost:8090") as c:
        started = asyncio.get_running_loop().time()
        answer = await _charge(c, issued)
        elapsed = asyncio.get_running_loop().time() - started
        assert 0.9 <= elapsed < 2.5
        assert answer.status_code == 202
        assert answer.headers["Retry-After"] == "2"
        payment_id = answer.json()["payment_id"]
        assert answer.json()["status_url"] == f"/shop/v1/payments/{payment_id}"
        view = await c.get(f"/shop/v1/payments/{payment_id}", headers=AUTH_A)
        assert view.json()["status"] == "charging"
        repeat = await _charge(c, issued)
        assert repeat.status_code == 409
        assert repeat.json()["payment_id"] == payment_id

        fake_flitt.charge_gate.set()
        await _wait_state(ctx, issued.token_id, "charged")
        view = await c.get(f"/shop/v1/payments/{payment_id}", headers=AUTH_A)
        assert view.json()["status"] == "charged"
        assert "receipt" in view.json()
        assert (await _charge(c, issued)).status_code == 200
    assert fake_flitt.charges() == 1
    await ledger(ctx)


async def test_shop_disconnecting_mid_charge_does_not_stop_it(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issued: Any,
    fake_flitt: Any,
    ledger: Ledger,
) -> None:
    fake_flitt.charge_gate = asyncio.Event()
    request = asyncio.create_task(_charge(shop_client, issued))
    await asyncio.wait_for(fake_flitt.charge_seen.wait(), 5)
    request.cancel()
    with pytest.raises(asyncio.CancelledError):
        await request
    fake_flitt.charge_gate.set()
    row = await _wait_state(shop_ctx, issued.token_id, "charged")
    assert row["receipt"] is not None
    await ledger(shop_ctx)


# ---------------------------------------------------------------------------
# Payment status read
# ---------------------------------------------------------------------------


async def test_payment_status_for_the_owning_shop_only(
    shop_client: httpx2.AsyncClient, issued: Any, fake_flitt: Any
) -> None:
    payment_id = (await _charge(shop_client, issued)).json()["payment_id"]
    view = await shop_client.get(f"/shop/v1/payments/{payment_id}", headers=AUTH_A)
    assert view.status_code == 200
    body = view.json()
    assert set(body) == {"payment_id", "status", "receipt", "simulated", "refunded", "refunds"}
    assert body["status"] == "charged"
    assert (body["refunded"], body["refunds"], body["simulated"]) == (0, [], False)

    other = await shop_client.get(f"/shop/v1/payments/{payment_id}", headers=AUTH_B)
    assert other.status_code == 404
    assert other.json()["error"]["code"] == "not_found"


async def test_payment_status_of_a_declined_and_a_needs_review_payment(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issue: Issue,
    card: Card,
    fake_flitt: Any,
) -> None:
    card_id = await card(shop_ctx)
    fake_flitt.charge = "declined"
    declined = await issue(shop_ctx, card_id=card_id)
    pay_id = (await _charge(shop_client, declined)).json()["payment_id"]
    body = (await shop_client.get(f"/shop/v1/payments/{pay_id}", headers=AUTH_A)).json()
    assert body["status"] == "declined"
    assert body["decline_reason"] == "declined"
    assert "receipt" not in body

    fake_flitt.charge = fake_flitt.status = "processing"
    pending = await issue(shop_ctx, card_id=card_id)
    pay_id = (await _charge(shop_client, pending)).json()["payment_id"]
    body = (await shop_client.get(f"/shop/v1/payments/{pay_id}", headers=AUTH_A)).json()
    assert body["status"] == "needs_review"
    assert "receipt" not in body and "decline_reason" not in body


# ---------------------------------------------------------------------------
# No secrets in logs or error bodies
# ---------------------------------------------------------------------------


async def test_no_token_or_secret_in_logs_or_bodies(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issue: Issue,
    card: Card,
    fake_flitt: Any,
    capsys: pytest.CaptureFixture[str],
    monkeypatch: pytest.MonkeyPatch,
) -> None:
    card_id = await card(shop_ctx)
    texts: list[str] = []
    tokens: list[str] = []
    for kind in ("approved", "declined", "rejected", "refused", "timeout", "other_amount"):
        fake_flitt.charge = kind
        fake_flitt.status = "not_found"
        issued = await issue(shop_ctx, card_id=card_id)
        tokens.append(issued.token)
        texts.append((await _charge(shop_client, issued)).text)
        texts.append((await _charge(shop_client, issued, amount=1)).text)
        texts.append(
            (await shop_client.post("/shop/v1/charges", headers=AUTH_B, json=issued.body())).text
        )

    # A forced SQL error: the Flitt order id collides with an existing payment's.
    async with shop_ctx.engines.read.connect() as conn:
        used = await conn.scalar(select(payments.c.flitt_order_id).limit(1))
    monkeypatch.setattr(charge_service, "new_pay_order_id", lambda: used)
    issued = await issue(shop_ctx, card_id=card_id)
    tokens.append(issued.token)
    failed = await _charge(shop_client, issued)
    assert failed.status_code == 500
    assert failed.json()["error"]["code"] == "internal_error"
    texts.append(failed.text)
    assert (await _token(shop_ctx, issued.token_id))["state"] == "issued"

    logs = capsys.readouterr().err
    assert "unhandled_error" in logs
    secrets_ = [
        *tokens,
        *(t[8:] for t in tokens),
        RECTOKEN,
        shop_ctx.settings.flitt_secret_key.get_secret_value() + "|",
        "dev-shop-a-key-not-a-secret",
        "dev-shop-b-key-not-a-secret",
        str(shop_ctx.keys.receipt["d"]),
    ]
    for text in [logs, *texts]:
        for secret in secrets_:
            assert secret not in text


async def test_audit_never_holds_the_token(
    shop_client: httpx2.AsyncClient, shop_ctx: AppContext, issued: Any
) -> None:
    payment_id = (await _charge(shop_client, issued)).json()["payment_id"]
    for entry in await _audit(shop_ctx, payment_id):
        dumped = json.dumps(entry)
        assert issued.token not in dumped
        assert RECTOKEN not in dumped


async def test_ten_tokens_keep_the_ledger_with_mixed_outcomes(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issue: Issue,
    card: Card,
    fake_flitt: Any,
    ledger: Ledger,
) -> None:
    card_id = await card(shop_ctx)
    unused = await issue(shop_ctx, card_id=card_id, shop_id=SHOP_B)
    for kind in ("approved", "declined", "processing", "refused", "rejected"):
        fake_flitt.charge = kind
        fake_flitt.status = "processing"
        await _charge(shop_client, await issue(shop_ctx, card_id=card_id))
        await ledger(shop_ctx)
    assert (await _token(shop_ctx, unused.token_id))["state"] == "issued"
