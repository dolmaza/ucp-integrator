"""Shop-door refunds: every Flitt outcome with its status, body, rows, ledger numbers and
audit entry; partial and full refunds, refusals, idempotent replay, one open refund per
payment, concurrency, simulated payments, the settle function, and no secrets."""

import asyncio
import json
import uuid
from collections.abc import Awaitable, Callable
from typing import Any

import httpx2
import pytest
from fastapi import FastAPI
from sqlalchemy import select

from ap2_mandates.receipts import PaymentReceipt, RefundRecord, verify_receipt
from flitt_ap2_layer.context import AppContext, get_context
from flitt_ap2_layer.db.schema import audit_log, mandate_sets, payments, refunds
from flitt_ap2_layer.flitt.signature import build_signature
from flitt_ap2_layer.services import refunds as refund_service

pytestmark = pytest.mark.anyio

SECRET = "test"
RECTOKEN = "rt-secret-9f8e7d6c5b4a39281706f5e4d3c2b1a0"
AUTH_A = {"Authorization": "Bearer dev-shop-a-key-not-a-secret"}
AUTH_B = {"Authorization": "Bearer dev-shop-b-key-not-a-secret"}
REVERSE = "/api/reverse/order_id"

Issue = Callable[..., Awaitable[Any]]
Card = Callable[..., Awaitable[str]]
Ledger = Callable[[AppContext], Awaitable[None]]


class RefundFlitt:
    """Flitt's `recurring`, `status` and `reverse`, faked and steered per test.

    `charge`: `"approved"` or `"declined"`. `reverse`: `"approved"`, `"declined"`,
    `"processing"`, `"weird"` (an unknown `reverse_status`), `"timeout"`, `"refused"`,
    `"rejected"`. `status_reversal`: when set, the `reversal_amount` a status read reports;
    otherwise the order's real total of approved reversals. `reverse_gate`: the reverse waits
    on it before answering.
    """

    def __init__(self) -> None:
        self.calls: list[tuple[str, dict[str, Any]]] = []
        self.charge = "approved"
        self.reverse = "approved"
        self.status_reversal: int | None = None
        self.reverse_gate: asyncio.Event | None = None
        self.reverse_seen = asyncio.Event()
        self.amounts: dict[str, int] = {}
        self.reversals: dict[str, dict[str, int]] = {}
        self.transport = httpx2.MockTransport(self.handle)

    def reverses(self) -> list[dict[str, Any]]:
        return [sent for path, sent in self.calls if path == REVERSE]

    @staticmethod
    def _signed(fields: dict[str, Any]) -> httpx2.Response:
        fields = {"merchant_id": 1549901, "response_status": "success", **fields}
        fields["signature"] = build_signature(fields, SECRET)
        return httpx2.Response(200, json={"response": fields})

    async def handle(self, request: httpx2.Request) -> httpx2.Response:
        sent = json.loads(request.content)["request"]
        path = request.url.path
        self.calls.append((path, sent))
        order_id = sent["order_id"]
        if path == "/api/recurring":
            self.amounts[order_id] = int(sent["amount"])
            return self._signed(
                {
                    "order_id": order_id,
                    "order_status": self.charge,
                    "amount": int(sent["amount"]),
                    "currency": "GEL",
                    "payment_id": "908070",
                    "rrn": "123456789012",
                    "rectoken": RECTOKEN,
                }
            )
        if path == "/api/status/order_id":
            total = sum(self.reversals.get(order_id, {}).values())
            reversal = self.status_reversal if self.status_reversal is not None else total
            amount = self.amounts.get(order_id, 0)
            return self._signed(
                {
                    "order_id": order_id,
                    "order_status": "reversed" if reversal == amount else "approved",
                    "amount": amount,
                    "currency": "GEL",
                    "actual_amount": amount - reversal,
                    "reversal_amount": reversal,
                }
            )
        if path == REVERSE:
            self.reverse_seen.set()
            if self.reverse_gate is not None:
                await self.reverse_gate.wait()
            kind = self.reverse
            if kind == "timeout":
                raise httpx2.ReadTimeout("read timed out")
            if kind == "refused":
                raise httpx2.ConnectError("connection refused")
            if kind == "rejected":
                failure = {
                    "response_status": "failure",
                    "error_code": "1022",
                    "error_message": "Invalid amount",
                }
                return httpx2.Response(200, json={"response": failure})
            status = {"approved": "approved", "declined": "declined"}.get(kind, kind)
            if kind == "approved":
                self.reversals.setdefault(order_id, {})[sent["reverse_id"]] = int(sent["amount"])
            return self._signed(
                {
                    "order_id": order_id,
                    "reverse_id": sent["reverse_id"],
                    "reverse_status": status,
                    "reversal_amount": int(sent["amount"]),
                    "transaction_id": "2307765926",
                }
            )
        return httpx2.Response(404)


@pytest.fixture
def fake_flitt() -> RefundFlitt:
    return RefundFlitt()


@pytest.fixture
async def shop_app(
    make_app: Callable[..., Awaitable[FastAPI]],
    shop_settings: Callable[..., Any],
    fake_flitt: RefundFlitt,
) -> FastAPI:
    return await make_app(shop_settings(flitt_refund_mode="real"), transport=fake_flitt.transport)


@pytest.fixture(autouse=True)
def _no_retry_delay(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(refund_service, "RETRY_DELAY_SECONDS", 0)


async def _charged(
    client: httpx2.AsyncClient,
    ctx: AppContext,
    issue: Issue,
    card: Card,
    amount: int = 8000,
    *,
    card_id: str | None = None,
) -> tuple[str, Any]:
    issued = await issue(ctx, card_id=card_id or await card(ctx), amount=amount)
    answer = await client.post("/shop/v1/charges", headers=AUTH_A, json=issued.body())
    assert answer.status_code == 200, answer.text
    return answer.json()["payment_id"], issued


@pytest.fixture
async def charged(
    shop_client: httpx2.AsyncClient, shop_ctx: AppContext, issue: Issue, card: Card
) -> tuple[str, Any]:
    return await _charged(shop_client, shop_ctx, issue, card)


async def _refund(
    client: httpx2.AsyncClient,
    payment_id: str,
    amount: int,
    *,
    key: str | None = None,
    auth: dict[str, str] = AUTH_A,
    **extra: Any,
) -> httpx2.Response:
    headers = {**auth, "Idempotency-Key": key or str(uuid.uuid4())}
    body = {"amount": amount, "currency": "GEL", **extra}
    return await client.post(f"/shop/v1/payments/{payment_id}/refunds", headers=headers, json=body)


async def _row(ctx: AppContext, table: Any, row_id: str) -> dict[str, Any]:
    async with ctx.engines.read.connect() as conn:
        row = (await conn.execute(select(table).where(table.c.id == row_id))).mappings().one()
    return dict(row)


async def _refund_rows(ctx: AppContext, payment_id: str) -> list[dict[str, Any]]:
    async with ctx.engines.read.connect() as conn:
        rows = (
            (await conn.execute(select(refunds).where(refunds.c.payment_id == payment_id)))
            .mappings()
            .all()
        )
    return [dict(r) for r in rows]


async def _actions(ctx: AppContext, payment_id: str) -> list[tuple[str, dict[str, Any]]]:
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
    return [(r["action"], json.loads(r["detail"])) for r in rows]


async def _spent(ctx: AppContext, payment_id: str) -> int:
    payment = await _row(ctx, payments, payment_id)
    return int((await _row(ctx, mandate_sets, payment["mandate_set_id"]))["spent"])


async def _record(client: httpx2.AsyncClient, record: str) -> RefundRecord:
    jwks = (await client.get("/.well-known/jwks.json")).json()["keys"]
    receipt_keys = [k for k in jwks if k["ap2_role"] == "receipt"]
    consent_keys = [k for k in jwks if k["ap2_role"] == "consent"]
    with pytest.raises(ValueError):
        verify_receipt(record, consent_keys)
    claims = verify_receipt(record, receipt_keys)
    assert isinstance(claims, RefundRecord)
    return claims


async def _receipt_reference(client: httpx2.AsyncClient, ctx: AppContext, payment_id: str) -> str:
    receipt = (await _row(ctx, payments, payment_id))["receipt"]
    claims = verify_receipt(receipt, ctx.keys.jwks()["keys"])
    assert isinstance(claims, PaymentReceipt)
    return claims.reference


# ---------------------------------------------------------------------------
# done: full and partial refunds
# ---------------------------------------------------------------------------


async def test_full_refund_is_200_with_a_signed_record(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    charged: tuple[str, Any],
    fake_flitt: RefundFlitt,
    ledger: Ledger,
) -> None:
    payment_id, _ = charged
    assert await _spent(shop_ctx, payment_id) == 8000
    answer = await _refund(shop_client, payment_id, 8000, reason="whole order returned")
    assert answer.status_code == 200, answer.text
    body = answer.json()
    assert set(body) == {"refund_id", "status", "record", "simulated"}
    assert body["status"] == "done"
    assert body["simulated"] is False
    assert body["refund_id"].startswith("rf_")

    claims = await _record(shop_client, body["record"])
    assert claims.status == "Success"
    assert claims.type == "refund"
    assert claims.jti == body["refund_id"]
    assert claims.payment_id == payment_id
    assert claims.amount == 8000
    assert claims.currency == "GEL"
    assert claims.simulated is False
    assert claims.iss == shop_ctx.settings.ap2_issuer
    assert claims.reference == await _receipt_reference(shop_client, shop_ctx, payment_id)

    sent = fake_flitt.reverses()
    assert len(sent) == 1
    assert sent[0]["reverse_id"] == body["refund_id"]
    assert int(sent[0]["amount"]) == 8000

    payment = await _row(shop_ctx, payments, payment_id)
    assert (payment["state"], payment["refunded"]) == ("refunded", 8000)
    row = await _row(shop_ctx, refunds, body["refund_id"])
    assert (row["state"], row["amount"], row["simulated"]) == ("done", 8000, 0)
    assert row["record"] == body["record"]
    assert await _spent(shop_ctx, payment_id) == 0
    actions = await _actions(shop_ctx, payment_id)
    assert [a for a, _ in actions][-2:] == ["refund_started", "refund_done"]
    assert actions[-2][1]["reason"] == "whole order returned"
    assert actions[-1][1]["record_id"] == body["refund_id"]

    view = (await shop_client.get(f"/shop/v1/payments/{payment_id}", headers=AUTH_A)).json()
    assert view["status"] == "refunded"
    assert view["refunded"] == 8000
    assert view["refunds"] == [{"refund_id": body["refund_id"], "amount": 8000, "status": "done"}]
    await ledger(shop_ctx)


async def test_two_partial_refunds_add_up(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    charged: tuple[str, Any],
    ledger: Ledger,
) -> None:
    payment_id, _ = charged
    first = await _refund(shop_client, payment_id, 3000)
    assert first.status_code == 200
    payment = await _row(shop_ctx, payments, payment_id)
    assert (payment["state"], payment["refunded"]) == ("charged", 3000)
    assert await _spent(shop_ctx, payment_id) == 5000
    await ledger(shop_ctx)

    view = (await shop_client.get(f"/shop/v1/payments/{payment_id}", headers=AUTH_A)).json()
    assert (view["status"], view["refunded"]) == ("charged", 3000)

    second = await _refund(shop_client, payment_id, 5000)
    assert second.status_code == 200
    payment = await _row(shop_ctx, payments, payment_id)
    assert (payment["state"], payment["refunded"]) == ("refunded", 8000)
    assert await _spent(shop_ctx, payment_id) == 0

    view = (await shop_client.get(f"/shop/v1/payments/{payment_id}", headers=AUTH_A)).json()
    assert view["refunds"] == [
        {"refund_id": first.json()["refund_id"], "amount": 3000, "status": "done"},
        {"refund_id": second.json()["refund_id"], "amount": 5000, "status": "done"},
    ]
    third = await _refund(shop_client, payment_id, 1)
    assert third.status_code == 409
    assert third.json()["error"]["code"] == "not_refundable"
    await ledger(shop_ctx)


# ---------------------------------------------------------------------------
# Refusals
# ---------------------------------------------------------------------------


async def test_refund_larger_than_what_is_left_is_409(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    charged: tuple[str, Any],
    fake_flitt: RefundFlitt,
    ledger: Ledger,
) -> None:
    payment_id, _ = charged
    assert (await _refund(shop_client, payment_id, 6000)).status_code == 200
    answer = await _refund(shop_client, payment_id, 2001)
    assert answer.status_code == 409
    error = answer.json()["error"]
    assert (error["code"], error["rule"]) == ("not_refundable", "amount")
    assert error["expected"] == "at most 2000 GEL"
    assert error["received"] == "2001 GEL"
    assert error["side_effects"] == "none"
    assert len(await _refund_rows(shop_ctx, payment_id)) == 1
    assert len(fake_flitt.reverses()) == 1
    await ledger(shop_ctx)


async def test_refund_of_a_payment_that_is_not_charged_is_409(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issue: Issue,
    card: Card,
    fake_flitt: RefundFlitt,
    ledger: Ledger,
) -> None:
    fake_flitt.charge = "declined"
    issued = await issue(shop_ctx, card_id=await card(shop_ctx))
    declined = await shop_client.post("/shop/v1/charges", headers=AUTH_A, json=issued.body())
    assert declined.status_code == 402
    payment_id = declined.json()["payment_id"]
    answer = await _refund(shop_client, payment_id, 100)
    assert answer.status_code == 409
    error = answer.json()["error"]
    assert (error["code"], error["rule"]) == ("not_refundable", "state")
    assert await _refund_rows(shop_ctx, payment_id) == []
    assert fake_flitt.reverses() == []
    await ledger(shop_ctx)


async def test_refund_of_another_shops_payment_or_an_unknown_one_is_404(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    charged: tuple[str, Any],
    fake_flitt: RefundFlitt,
) -> None:
    payment_id, _ = charged
    for answer in (
        await _refund(shop_client, payment_id, 100, auth=AUTH_B),
        await _refund(shop_client, "pay_unknown", 100),
    ):
        assert answer.status_code == 404
        assert answer.json()["error"]["code"] == "not_found"
    assert await _refund_rows(shop_ctx, payment_id) == []
    assert fake_flitt.reverses() == []


async def test_other_currency_and_bad_bodies_are_refused(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    charged: tuple[str, Any],
    fake_flitt: RefundFlitt,
) -> None:
    payment_id, _ = charged
    other = await _refund(shop_client, payment_id, 100, currency="USD")
    assert other.status_code == 409
    error = other.json()["error"]
    assert (error["code"], error["rule"]) == ("not_refundable", "currency")
    assert (error["expected"], error["received"]) == ("GEL", "USD")
    bad_amounts: list[Any] = [0, -5, "100", 1.5, 10**12 + 1]
    for amount in bad_amounts:
        bad = await _refund(shop_client, payment_id, amount)
        assert bad.status_code == 422
        assert bad.json()["error"]["rule"] == "amount"
    no_key = await shop_client.post(
        f"/shop/v1/payments/{payment_id}/refunds",
        headers=AUTH_A,
        json={"amount": 100, "currency": "GEL"},
    )
    assert no_key.status_code == 422
    assert no_key.json()["error"]["code"] == "idempotency_key_missing"
    no_auth = await shop_client.post(
        f"/shop/v1/payments/{payment_id}/refunds",
        headers={"Idempotency-Key": str(uuid.uuid4())},
        json={"amount": 100, "currency": "GEL"},
    )
    assert no_auth.status_code == 401
    assert await _refund_rows(shop_ctx, payment_id) == []
    assert fake_flitt.reverses() == []


# ---------------------------------------------------------------------------
# Each Flitt outcome
# ---------------------------------------------------------------------------


@pytest.mark.parametrize(
    ("kind", "code", "state", "action", "calls"),
    [
        ("declined", 502, "failed", "refund_failed", 1),
        ("rejected", 502, "failed", "refund_failed", 1),
        ("refused", 502, "failed", "refund_failed", 3),
        ("processing", 202, "pending", "refund_started", 1),
        ("weird", 202, "unknown", "refund_unknown", 1),
        ("timeout", 202, "unknown", "refund_unknown", 3),
    ],
)
async def test_each_flitt_outcome(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    charged: tuple[str, Any],
    fake_flitt: RefundFlitt,
    ledger: Ledger,
    kind: str,
    code: int,
    state: str,
    action: str,
    calls: int,
) -> None:
    payment_id, _ = charged
    fake_flitt.reverse = kind
    answer = await _refund(shop_client, payment_id, 3000)
    assert answer.status_code == code, answer.text
    body = answer.json()
    rows = await _refund_rows(shop_ctx, payment_id)
    assert len(rows) == 1
    row = rows[0]
    assert row["state"] == state
    if code == 502:
        error = body["error"]
        assert error["code"] == "refund_failed"
        assert error["side_effects"] == "none"
        assert body["refund_id"] == row["id"]
        claims = await _record(shop_client, body["record"])
        assert (claims.status, claims.jti, claims.amount) == ("Error", row["id"], 3000)
        assert row["record"] == body["record"]
    else:
        assert body == {"refund_id": row["id"], "status": state, "simulated": False}
        assert answer.headers["Retry-After"] == "2"
        assert row["record"] is None
    sent = fake_flitt.reverses()
    assert len(sent) == calls
    assert {s["reverse_id"] for s in sent} == {row["id"]}
    payment = await _row(shop_ctx, payments, payment_id)
    assert (payment["state"], payment["refunded"]) == ("charged", 0)
    assert await _spent(shop_ctx, payment_id) == 8000
    assert [a for a, _ in await _actions(shop_ctx, payment_id)][-1] == action
    view = (await shop_client.get(f"/shop/v1/payments/{payment_id}", headers=AUTH_A)).json()
    assert view["refunded"] == 0
    assert view["refunds"] == [{"refund_id": row["id"], "amount": 3000, "status": state}]
    await ledger(shop_ctx)


async def test_a_failed_refund_does_not_block_the_next_one(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    charged: tuple[str, Any],
    fake_flitt: RefundFlitt,
    ledger: Ledger,
) -> None:
    payment_id, _ = charged
    fake_flitt.reverse = "declined"
    assert (await _refund(shop_client, payment_id, 8000)).status_code == 502
    fake_flitt.reverse = "approved"
    assert (await _refund(shop_client, payment_id, 8000)).status_code == 200
    await ledger(shop_ctx)


# ---------------------------------------------------------------------------
# Idempotency and one open refund per payment
# ---------------------------------------------------------------------------


async def test_same_key_replays_with_one_flitt_call(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    charged: tuple[str, Any],
    fake_flitt: RefundFlitt,
    ledger: Ledger,
) -> None:
    payment_id, _ = charged
    key = str(uuid.uuid4())
    first = await _refund(shop_client, payment_id, 8000, key=key)
    again = await _refund(shop_client, payment_id, 8000, key=key)
    assert first.status_code == again.status_code == 200
    assert first.json() == again.json()
    assert len(fake_flitt.reverses()) == 1
    other = await _refund(shop_client, payment_id, 7000, key=key)
    assert other.status_code == 422
    assert other.json()["error"]["code"] == "idempotency_key_reused"
    assert len(await _refund_rows(shop_ctx, payment_id)) == 1
    await ledger(shop_ctx)


async def test_same_key_replays_a_failed_refund(
    shop_client: httpx2.AsyncClient, charged: tuple[str, Any], fake_flitt: RefundFlitt
) -> None:
    payment_id, _ = charged
    fake_flitt.reverse = "declined"
    key = str(uuid.uuid4())
    first = await _refund(shop_client, payment_id, 100, key=key)
    fake_flitt.reverse = "approved"
    again = await _refund(shop_client, payment_id, 100, key=key)
    assert first.status_code == again.status_code == 502
    assert first.json()["refund_id"] == again.json()["refund_id"]
    assert len(fake_flitt.reverses()) == 1


async def test_same_key_on_an_unknown_refund_sends_the_same_reverse_id(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    charged: tuple[str, Any],
    fake_flitt: RefundFlitt,
    ledger: Ledger,
) -> None:
    payment_id, _ = charged
    fake_flitt.reverse = "weird"
    key = str(uuid.uuid4())
    first = await _refund(shop_client, payment_id, 2000, key=key)
    assert first.json()["status"] == "unknown"
    fake_flitt.reverse = "approved"
    again = await _refund(shop_client, payment_id, 2000, key=key)
    assert again.status_code == 200
    assert again.json()["refund_id"] == first.json()["refund_id"]
    assert {s["reverse_id"] for s in fake_flitt.reverses()} == {first.json()["refund_id"]}
    assert (await _row(shop_ctx, payments, payment_id))["refunded"] == 2000
    await ledger(shop_ctx)


async def test_second_refund_while_one_is_unknown_is_409(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    charged: tuple[str, Any],
    fake_flitt: RefundFlitt,
    ledger: Ledger,
) -> None:
    payment_id, _ = charged
    fake_flitt.reverse = "timeout"
    assert (await _refund(shop_client, payment_id, 1000)).json()["status"] == "unknown"
    fake_flitt.reverse = "approved"
    answer = await _refund(shop_client, payment_id, 1000)
    assert answer.status_code == 409
    error = answer.json()["error"]
    assert error["code"] == "refund_in_progress"
    assert error["retryable"] is True
    assert error["retry_after_seconds"] == 2
    assert answer.headers["Retry-After"] == "2"
    assert len(await _refund_rows(shop_ctx, payment_id)) == 1
    assert len(fake_flitt.reverses()) == 3
    await ledger(shop_ctx)


async def test_ten_concurrent_refunds_make_one_flitt_call(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    charged: tuple[str, Any],
    fake_flitt: RefundFlitt,
    ledger: Ledger,
) -> None:
    payment_id, _ = charged
    fake_flitt.reverse_gate = asyncio.Event()
    tasks = [asyncio.create_task(_refund(shop_client, payment_id, 500)) for _ in range(10)]
    await asyncio.wait_for(fake_flitt.reverse_seen.wait(), 5)
    await asyncio.sleep(0.2)
    fake_flitt.reverse_gate.set()
    answers = await asyncio.gather(*tasks)
    codes = sorted(a.status_code for a in answers)
    assert codes == [200] + [409] * 9
    for answer in answers:
        if answer.status_code == 409:
            assert answer.json()["error"]["code"] == "refund_in_progress"
            assert answer.headers["Retry-After"] == "2"
    assert len(fake_flitt.reverses()) == 1
    assert (await _row(shop_ctx, payments, payment_id))["refunded"] == 500
    await ledger(shop_ctx)


# ---------------------------------------------------------------------------
# Simulated payments
# ---------------------------------------------------------------------------


async def test_simulated_payment_is_refunded_by_the_simulated_gateway_in_real_mode(
    make_app: Callable[..., Awaitable[FastAPI]],
    shop_settings: Callable[..., Any],
    fake_flitt: RefundFlitt,
    issue: Issue,
    card: Card,
    ledger: Ledger,
) -> None:
    app = await make_app(
        shop_settings(flitt_charge_mode="simulated", flitt_refund_mode="real"),
        transport=fake_flitt.transport,
    )
    ctx = get_context(app)
    transport = httpx2.ASGITransport(app=app, raise_app_exceptions=False)
    async with httpx2.AsyncClient(transport=transport, base_url="http://localhost:8090") as client:
        payment_id, _ = await _charged(client, ctx, issue, card)
        assert (await _row(ctx, payments, payment_id))["simulated"] == 1
        answer = await _refund(client, payment_id, 8000)
        assert answer.status_code == 200, answer.text
        body = answer.json()
        assert body["simulated"] is True
        assert (await _record(client, body["record"])).simulated is True
    assert fake_flitt.calls == []
    row = await _row(ctx, refunds, body["refund_id"])
    assert (row["state"], row["simulated"]) == ("done", 1)
    assert [a for a, d in await _actions(ctx, payment_id)][-1] == "refund_done"
    assert (await _actions(ctx, payment_id))[-1][1]["simulated"] is True
    await ledger(ctx)


# ---------------------------------------------------------------------------
# The settle function (for the reconciler)
# ---------------------------------------------------------------------------


async def test_timeout_leaves_unknown_and_settle_finishes_it_from_reversal_amount(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    charged: tuple[str, Any],
    fake_flitt: RefundFlitt,
    ledger: Ledger,
) -> None:
    payment_id, _ = charged
    assert (await _refund(shop_client, payment_id, 1000)).status_code == 200
    fake_flitt.reverse = "timeout"
    answer = await _refund(shop_client, payment_id, 3000)
    assert answer.status_code == 202
    assert answer.headers["Retry-After"] == "2"
    refund_id = answer.json()["refund_id"]
    assert answer.json()["status"] == "unknown"
    await ledger(shop_ctx)

    # A wrong total leaves it as it is; the right one (1000 done + 3000) finishes it.
    fake_flitt.status_reversal = 2000
    row = await refund_service.settle_refund(shop_ctx, refund_id)
    assert row["state"] == "unknown"
    fake_flitt.status_reversal = 4000
    reverses_before = len(fake_flitt.reverses())
    row = await refund_service.settle_refund(shop_ctx, refund_id)
    assert row["state"] == "done"
    assert len(fake_flitt.reverses()) == reverses_before
    claims = await _record(shop_client, row["record"])
    assert (claims.status, claims.amount) == ("Success", 3000)
    payment = await _row(shop_ctx, payments, payment_id)
    assert (payment["state"], payment["refunded"]) == ("charged", 4000)
    assert await _spent(shop_ctx, payment_id) == 4000
    assert [a for a, _ in await _actions(shop_ctx, payment_id)][-1] == "refund_done"
    view = (await shop_client.get(f"/shop/v1/payments/{payment_id}", headers=AUTH_A)).json()
    assert [r["status"] for r in view["refunds"]] == ["done", "done"]
    assert view["refunded"] == 4000
    # A final refund is returned as it is.
    assert (await refund_service.settle_refund(shop_ctx, refund_id))["state"] == "done"
    await ledger(shop_ctx)


async def test_settle_sends_the_reverse_again_when_flitt_has_not_reversed(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    charged: tuple[str, Any],
    fake_flitt: RefundFlitt,
    ledger: Ledger,
) -> None:
    payment_id, _ = charged
    fake_flitt.reverse = "processing"
    answer = await _refund(shop_client, payment_id, 8000)
    assert answer.json()["status"] == "pending"
    fake_flitt.reverse = "approved"
    row = await refund_service.settle_refund(shop_ctx, answer.json()["refund_id"])
    assert row["state"] == "done"
    assert [s["reverse_id"] for s in fake_flitt.reverses()] == [row["id"], row["id"]]
    assert (await _row(shop_ctx, payments, payment_id))["state"] == "refunded"
    await ledger(shop_ctx)


# ---------------------------------------------------------------------------
# No secrets
# ---------------------------------------------------------------------------


async def test_no_secret_in_logs_or_bodies(
    shop_client: httpx2.AsyncClient,
    shop_ctx: AppContext,
    issue: Issue,
    card: Card,
    fake_flitt: RefundFlitt,
    capsys: pytest.CaptureFixture[str],
) -> None:
    texts: list[str] = []
    tokens: list[str] = []
    card_id = await card(shop_ctx)
    for kind in ("approved", "declined", "rejected", "refused", "timeout", "weird"):
        fake_flitt.reverse = kind
        payment_id, issued = await _charged(shop_client, shop_ctx, issue, card, card_id=card_id)
        tokens.append(issued.token)
        texts.append((await _refund(shop_client, payment_id, 100)).text)
        texts.append((await _refund(shop_client, payment_id, 100)).text)
        texts.append((await _refund(shop_client, payment_id, 100, auth=AUTH_B)).text)
        texts.append((await _refund(shop_client, payment_id, 10**6)).text)
        texts.append(
            (await shop_client.get(f"/shop/v1/payments/{payment_id}", headers=AUTH_A)).text
        )
    logs = capsys.readouterr().err
    async with shop_ctx.engines.read.connect() as conn:
        details = [d for (d,) in (await conn.execute(select(audit_log.c.detail))).all()]
    secrets_ = [
        *tokens,
        *(t[8:] for t in tokens),
        RECTOKEN,
        shop_ctx.settings.flitt_secret_key.get_secret_value() + "|",
        "dev-shop-a-key-not-a-secret",
        "dev-shop-b-key-not-a-secret",
        str(shop_ctx.keys.receipt["d"]),
    ]
    for text in [logs, *texts, *details]:
        for secret in secrets_:
            assert secret not in text
