"""The reconciler tick: each expiry, payment settling by status read under the positive-answer
rules, step isolation, the refund hook, and the three cases of D4 row 18 (finalize race,
crash between the redeem commit and the Flitt call, a token issued before a restart)."""

import asyncio
import importlib.util
import json
import uuid
from collections.abc import Awaitable, Callable
from pathlib import Path
from types import ModuleType
from typing import Any

import httpx2
import pytest
from fastapi import FastAPI
from sqlalchemy import select

from ap2_mandates.receipts import PaymentReceipt, verify_receipt
from flitt_ap2_layer.context import AppContext, get_context
from flitt_ap2_layer.db.schema import (
    audit_log,
    cards,
    mandate_sets,
    payment_requests,
    payment_tokens,
    payments,
    proposals,
)
from flitt_ap2_layer.flitt.signature import build_signature
from flitt_ap2_layer.loops import background_ticks
from flitt_ap2_layer.registry import shop_registry
from flitt_ap2_layer.services import charges as charge_service
from flitt_ap2_layer.services import reconciler

pytestmark = pytest.mark.anyio


def _load_shop_support() -> ModuleType:
    """The shop tests' row writers and fake Flitt (tests/shop/conftest.py), as plain code."""
    path = Path(__file__).parent / "shop" / "conftest.py"
    spec = importlib.util.spec_from_file_location("t21_shop_support", path)
    assert spec is not None and spec.loader is not None
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


sh = _load_shop_support()
AUTH_A = sh.AUTH_A
AUTH_B = sh.AUTH_B
SHOP_A = sh.SHOP_A
RECTOKEN = sh.RECTOKEN


class Fake(sh.FakeFlitt):
    """The shop tests' fake, plus `expired`, `reversed` and `http500` status answers."""

    def _answer(self, kind: str, sent: dict[str, Any], amount: int | None) -> httpx2.Response:
        if kind == "http500":
            return httpx2.Response(500, text="upstream broke")
        if kind in ("expired", "reversed"):
            fields: dict[str, Any] = {
                "order_id": sent["order_id"],
                "merchant_id": 1549901,
                "order_status": kind,
                "response_status": "success",
                "amount": amount or 0,
                "currency": "GEL",
                "rectoken": RECTOKEN,
            }
            fields["signature"] = build_signature(fields, sh.SECRET)
            return httpx2.Response(200, json={"response": fields})
        return super()._answer(kind, sent, amount)

    status_gate: asyncio.Event | None = None

    async def handle(self, request: httpx2.Request) -> httpx2.Response:
        if request.url.path == "/api/status/order_id" and self.status_gate is not None:
            self.calls.append((request.url.path, json.loads(request.content)["request"]))
            await self.status_gate.wait()
            self.calls.pop()  # counted once, by the parent below
        return await super().handle(request)

    def status_reads(self) -> int:
        return self.paths().count("/api/status/order_id")


@pytest.fixture(autouse=True)
def no_retry_wait(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(reconciler, "STATUS_RETRY_DELAY_SECONDS", 0)


@pytest.fixture
def fake() -> Fake:
    return Fake()


@pytest.fixture
def real_settings(make_settings: Callable[..., Any], tmp_path: Path) -> Any:
    registry = tmp_path / "shops.two.toml"
    registry.write_text(sh.REGISTRY, encoding="utf-8")
    return make_settings(shop_registry_path=registry, flitt_charge_mode="real")


async def _started(ctx: AppContext) -> AppContext:
    """Wait for the start-up tick, so it never races the test's own ticks."""
    for _ in range(500):
        if ctx.health.reconciler_last_run is not None:
            return ctx
        await asyncio.sleep(0.01)
    raise AssertionError("the start-up tick never finished")


@pytest.fixture
async def rapp(make_app: Callable[..., Awaitable[FastAPI]], real_settings: Any, fake: Fake) -> Any:
    return await make_app(real_settings, transport=fake.transport)


@pytest.fixture
async def rctx(rapp: FastAPI) -> AppContext:
    return await _started(get_context(rapp))


@pytest.fixture
async def rclient(rapp: FastAPI) -> Any:
    transport = httpx2.ASGITransport(app=rapp, raise_app_exceptions=False)
    async with httpx2.AsyncClient(transport=transport, base_url="http://localhost:8090") as c:
        yield c


async def _issue(ctx: AppContext, **kw: Any) -> Any:
    """An issued token on the one saved card (saved first if there is none)."""
    async with ctx.engines.read.connect() as conn:
        saved = (
            await conn.execute(select(cards.c.id).where(cards.c.state == "saved"))
        ).scalar_one_or_none()
    card_id = str(saved) if saved is not None else await sh.save_card(ctx)
    return await sh.issue_token(ctx, card_id=card_id, **kw)


async def _crash_after_redeem(ctx: AppContext, issued: Any) -> str:
    """The redeem transaction commits a `charging` payment; the process dies before the
    Flitt call (nothing is sent). Returns the payment id."""
    shop = shop_registry(ctx).by_id(SHOP_A)
    assert shop is not None
    b = issued.body()
    started = await charge_service._redeem(
        ctx,
        shop,
        charge_service.ChargeRequest(
            token=b["token"],
            checkout_hash=b["checkout_hash"],
            amount=b["amount"],
            currency=b["currency"],
            shop_order_ref=b["shop_order_ref"],
        ),
    )
    assert isinstance(started, charge_service._Started)
    return started.payment_id


async def _needs_review(client: httpx2.AsyncClient, ctx: AppContext, fake: Fake) -> Any:
    """A payment left `needs_review` by the charge path (charge and status read time out)."""
    issued = await _issue(ctx)
    fake.charge, fake.status = "timeout", "timeout"
    answer = await client.post("/shop/v1/charges", headers=AUTH_A, json=issued.body())
    assert answer.status_code == 202
    return issued, answer.json()["payment_id"]


async def _payment(ctx: AppContext, payment_id: str) -> Any:
    async with ctx.engines.read.connect() as conn:
        return (await conn.execute(select(payments).where(payments.c.id == payment_id))).one()


async def _set(ctx: AppContext, ms_id: str) -> Any:
    async with ctx.engines.read.connect() as conn:
        return (await conn.execute(select(mandate_sets).where(mandate_sets.c.id == ms_id))).one()


async def _live(ctx: AppContext, pr_id: str) -> int:
    async with ctx.engines.read.connect() as conn:
        stmt = select(payment_requests.c.live).where(payment_requests.c.id == pr_id)
        return int((await conn.execute(stmt)).scalar_one())


async def _actions(ctx: AppContext, subject: str | None = None) -> list[str]:
    stmt = select(audit_log.c.action).order_by(audit_log.c.seq)
    if subject is not None:
        stmt = stmt.where(audit_log.c.subject == subject)
    async with ctx.engines.read.connect() as conn:
        return [str(r.action) for r in await conn.execute(stmt)]


def _no_secrets(text: str, *tokens: str) -> None:
    assert RECTOKEN not in text
    for token in tokens:
        assert token not in text


# ---------------------------------------------------------------------------
# Expiries
# ---------------------------------------------------------------------------


async def test_token_expiry_releases_the_reservation(
    rctx: AppContext, clock: Any, capsys: Any
) -> None:
    issued = await _issue(rctx)
    later = await _issue(rctx, expires_in=1200)
    clock.advance(601)
    await reconciler.tick(rctx)
    async with rctx.engines.read.connect() as conn:
        states = dict(
            (r.id, r.state)
            for r in await conn.execute(select(payment_tokens.c.id, payment_tokens.c.state))
        )
    assert states == {issued.token_id: "expired", later.token_id: "issued"}
    assert (await _set(rctx, issued.mandate_set_id)).reserved == 0
    assert await _live(rctx, issued.payment_request_id) == 0
    assert "token_expired" in await _actions(rctx, issued.payment_request_id)
    assert rctx.health.reconciler_last_run == clock()
    await sh.ledger_ok(rctx)
    _no_secrets(capsys.readouterr().err, issued.token, later.token)


async def test_approval_expiry_refuses_and_releases_nothing(rctx: AppContext, clock: Any) -> None:
    issued = await _issue(rctx, expires_in=3600)
    now = clock()
    ids = {"due": f"pr_{uuid.uuid4().hex}", "fresh": f"pr_{uuid.uuid4().hex}"}
    async with rctx.engines.write.begin() as conn:
        for name, pr_id in ids.items():
            await conn.execute(
                payment_requests.insert().values(
                    id=pr_id,
                    mandate_set_id=issued.mandate_set_id,
                    agent_kid="agent-kid",
                    shop_id=SHOP_A,
                    transaction_id=f"txn-{pr_id}",
                    amount=500,
                    currency="GEL",
                    state="pending_approval",
                    live=1,
                    idem_key=pr_id,
                    request_hash="rh",
                    created_at=now,
                    approval_expires_at=now + (900 if name == "due" else 1800),
                )
            )
    clock.advance(900)
    await reconciler.tick(rctx)
    async with rctx.engines.read.connect() as conn:
        rows = {
            r.id: r
            for r in await conn.execute(
                select(payment_requests).where(payment_requests.c.id.in_(ids.values()))
            )
        }
    due, fresh = rows[ids["due"]], rows[ids["fresh"]]
    assert (due.state, due.live, due.message, due.decided_at) == (
        "refused",
        0,
        "approval_expired",
        clock(),
    )
    assert (fresh.state, fresh.live) == ("pending_approval", 1)
    assert await _actions(rctx, ids["due"]) == ["approval_expired"]
    assert (await _set(rctx, issued.mandate_set_id)).reserved == issued.amount
    await sh.ledger_ok(rctx)


async def test_proposal_expiry(rctx: AppContext, clock: Any) -> None:
    now = clock()
    async with rctx.engines.write.begin() as conn:
        for pid, state, ttl in (
            ("lp_due", "proposed", 1800),
            ("lp_fresh", "proposed", 3600),
            ("lp_done", "confirmed", 1800),
        ):
            await conn.execute(
                proposals.insert().values(
                    id=pid,
                    agent_kid="agent-kid",
                    agent_jwk="{}",
                    kind="general",
                    limits="{}",
                    state=state,
                    created_at=now,
                    expires_at=now + ttl,
                )
            )
    clock.advance(1800)
    await reconciler.tick(rctx)
    async with rctx.engines.read.connect() as conn:
        states = dict((r.id, r.state) for r in await conn.execute(select(proposals)))
    assert states == {"lp_due": "expired", "lp_fresh": "proposed", "lp_done": "confirmed"}
    assert await _actions(rctx, "lp_due") == ["proposal_expired"]


async def test_pending_card_expiry(rctx: AppContext, clock: Any) -> None:
    async with rctx.engines.write.begin() as conn:
        await conn.execute(
            cards.insert().values(
                id="card_pending",
                flitt_order_id="gaia26-save-x",
                state="pending",
                simulated=0,
                created_at=clock(),
            )
        )
    clock.advance(1799)
    await reconciler.tick(rctx)
    async with rctx.engines.read.connect() as conn:
        assert (await conn.execute(select(cards.c.state))).scalar_one() == "pending"
    clock.advance(1)
    await reconciler.tick(rctx)
    async with rctx.engines.read.connect() as conn:
        assert (await conn.execute(select(cards.c.state))).scalar_one() == "expired"


# ---------------------------------------------------------------------------
# Payments
# ---------------------------------------------------------------------------


async def test_charging_payment_younger_than_15_s_is_skipped(
    rctx: AppContext, fake: Fake, clock: Any
) -> None:
    issued = await _issue(rctx)
    payment_id = await _crash_after_redeem(rctx, issued)
    clock.advance(14)
    await reconciler.tick(rctx)
    assert fake.calls == []
    assert (await _payment(rctx, payment_id)).state == "charging"
    await sh.ledger_ok(rctx)


@pytest.mark.parametrize(
    ("status", "state", "reason"),
    [
        ("approved", "charged", None),
        ("declined", "declined", "declined"),
        ("expired", "declined", "expired"),
    ],
)
async def test_charging_payment_settles_by_status(
    rctx: AppContext,
    rclient: httpx2.AsyncClient,
    fake: Fake,
    clock: Any,
    status: str,
    state: str,
    reason: str | None,
    capsys: Any,
) -> None:
    issued = await _issue(rctx)
    payment_id = await _crash_after_redeem(rctx, issued)
    fake.status, fake.last_amount = status, issued.amount
    clock.advance(16)
    await reconciler.tick(rctx)
    assert fake.paths() == ["/api/status/order_id"]
    row = await _payment(rctx, payment_id)
    assert (row.state, row.decline_reason) == (state, reason)
    ms = await _set(rctx, issued.mandate_set_id)
    if state == "charged":
        assert (ms.reserved, ms.spent) == (0, issued.amount)
        assert await _live(rctx, issued.payment_request_id) == 1
        jwks = (await rclient.get("/.well-known/jwks.json")).json()["keys"]
        claims = verify_receipt(row.receipt, [k for k in jwks if k["ap2_role"] == "receipt"])
        assert isinstance(claims, PaymentReceipt)
        assert (claims.payment_id, claims.amount) == (payment_id, issued.amount)
        assert claims.reference == issued.reference
        assert claims.transaction_id == issued.checkout_hash
        view = await rclient.get(f"/shop/v1/payments/{payment_id}", headers=AUTH_A)
        assert view.json()["receipt"] == row.receipt
    else:
        assert (ms.reserved, ms.spent) == (0, 0)
        assert await _live(rctx, issued.payment_request_id) == 0
        assert row.receipt is None
    assert (await _actions(rctx, payment_id))[-1] == (
        "payment_charged" if state == "charged" else "payment_declined"
    )
    await sh.ledger_ok(rctx)
    _no_secrets(capsys.readouterr().err, issued.token)


async def test_order_not_found_stays_at_20_s_and_declines_at_40_s(
    rctx: AppContext, fake: Fake, clock: Any
) -> None:
    issued = await _issue(rctx)
    payment_id = await _crash_after_redeem(rctx, issued)
    fake.status = "not_found"
    clock.advance(20)
    await reconciler.tick(rctx)
    assert fake.status_reads() == 1
    assert (await _payment(rctx, payment_id)).state == "charging"
    assert (await _set(rctx, issued.mandate_set_id)).reserved == issued.amount
    await sh.ledger_ok(rctx)

    clock.advance(20)
    await reconciler.tick(rctx)
    row = await _payment(rctx, payment_id)
    assert (row.state, row.decline_reason) == ("declined", "psp_not_reached")
    assert (await _set(rctx, issued.mandate_set_id)).reserved == 0
    assert await _live(rctx, issued.payment_request_id) == 0
    await sh.ledger_ok(rctx)


@pytest.mark.parametrize("failure", ["timeout", "http500"])
async def test_failed_status_read_leaves_the_payment(
    rctx: AppContext, rclient: httpx2.AsyncClient, fake: Fake, clock: Any, failure: str
) -> None:
    issued, payment_id = await _needs_review(rclient, rctx, fake)
    before = fake.status_reads()
    fake.status = failure
    clock.advance(60)
    await reconciler.tick(rctx)
    assert fake.status_reads() - before == 3  # one read and two retries
    assert (await _payment(rctx, payment_id)).state == "needs_review"
    assert (await _set(rctx, issued.mandate_set_id)).reserved == issued.amount
    assert rctx.health.flitt_last_error in ("FlittUnknown", "FlittBadAnswer")
    assert rctx.health.reconciler_last_run == clock()  # a Flitt failure is not a step failure
    await sh.ledger_ok(rctx)


@pytest.mark.parametrize("answer", ["other_amount", "other_order", "processing", "reversed"])
async def test_mismatch_or_unclear_answer_stays_needs_review(
    rctx: AppContext,
    rclient: httpx2.AsyncClient,
    fake: Fake,
    clock: Any,
    answer: str,
    capsys: Any,
) -> None:
    issued, payment_id = await _needs_review(rclient, rctx, fake)
    fake.status, fake.last_amount = answer, issued.amount
    clock.advance(60)
    capsys.readouterr()
    await reconciler.tick(rctx)
    row = await _payment(rctx, payment_id)
    assert (row.state, row.receipt) == ("needs_review", None)
    assert (await _set(rctx, issued.mandate_set_id)).reserved == issued.amount
    err = capsys.readouterr().err
    if answer.startswith("other_"):
        assert "charge_answer_mismatch" in err
    _no_secrets(err, issued.token)
    await sh.ledger_ok(rctx)


async def test_needs_review_payment_is_charged_on_the_next_good_read(
    rctx: AppContext, rclient: httpx2.AsyncClient, fake: Fake, clock: Any
) -> None:
    issued, payment_id = await _needs_review(rclient, rctx, fake)
    fake.status, fake.last_amount = "approved", issued.amount
    clock.advance(30)
    await reconciler.tick(rctx)
    assert (await _payment(rctx, payment_id)).state == "charged"
    repeat = await rclient.post("/shop/v1/charges", headers=AUTH_A, json=issued.body())
    assert repeat.status_code == 200 and repeat.json()["payment_id"] == payment_id
    assert fake.charges() == 1
    await sh.ledger_ok(rctx)


async def test_needs_review_is_polled_for_24_hours_only(
    rctx: AppContext, rclient: httpx2.AsyncClient, fake: Fake, clock: Any
) -> None:
    _, payment_id = await _needs_review(rclient, rctx, fake)
    before = fake.status_reads()
    fake.status = "declined"
    clock.advance(24 * 3600)
    await reconciler.tick(rctx)
    assert fake.status_reads() == before
    assert (await _payment(rctx, payment_id)).state == "needs_review"


# ---------------------------------------------------------------------------
# Step isolation and the refund hook
# ---------------------------------------------------------------------------


async def test_a_failing_step_does_not_stop_the_others_and_the_next_tick_runs(
    rctx: AppContext, clock: Any, monkeypatch: pytest.MonkeyPatch, capsys: Any
) -> None:
    issued = await _issue(rctx)
    original = reconciler.expire_approvals
    calls: list[str] = []

    async def broken(ctx: AppContext) -> int:
        calls.append("broken")
        raise RuntimeError("database fell over")

    async def refund_settler(ctx: AppContext) -> None:
        calls.append("refunds")

    async def broken_settler(ctx: AppContext) -> None:
        raise RuntimeError("refunds fell over")

    monkeypatch.setattr(reconciler, "expire_approvals", broken)
    monkeypatch.setattr(reconciler, "REFUND_SETTLERS", [broken_settler, refund_settler])
    rctx.health.reconciler_last_run = None
    clock.advance(601)
    capsys.readouterr()
    await reconciler.tick(rctx)
    assert calls == ["broken", "refunds"]
    async with rctx.engines.read.connect() as conn:
        state = (await conn.execute(select(payment_tokens.c.state))).scalar_one()
    assert state == "expired"  # the step after the broken one ran
    assert rctx.health.reconciler_last_run is None
    err = capsys.readouterr().err
    assert err.count("reconciler_step_failed") == 2
    assert "database fell over" not in err

    monkeypatch.setattr(reconciler, "expire_approvals", original)
    monkeypatch.setattr(reconciler, "REFUND_SETTLERS", [refund_settler])
    clock.advance(30)
    await reconciler.tick(rctx)
    assert rctx.health.reconciler_last_run == clock()
    assert calls == ["broken", "refunds", "refunds"]
    await sh.ledger_ok(rctx)
    _no_secrets(err, issued.token)


async def test_background_ticks_hold_the_reconciler() -> None:
    assert background_ticks() == [reconciler.tick]


# ---------------------------------------------------------------------------
# D4 row 18
# ---------------------------------------------------------------------------


async def test_callback_reconciler_and_charge_finalize_one_payment_once(
    rctx: AppContext, rclient: httpx2.AsyncClient, fake: Fake, clock: Any, capsys: Any
) -> None:
    issued = await _issue(rctx)
    fake.charge_gate = asyncio.Event()
    fake.status, fake.last_amount = "approved", issued.amount
    charge = asyncio.create_task(
        rclient.post("/shop/v1/charges", headers=AUTH_A, json=issued.body())
    )
    await fake.charge_seen.wait()
    row = await _payment_by_token(rctx, issued.token_id)
    assert row.state == "charging"
    clock.advance(20)  # old enough for the reconciler
    callback = {
        "order_id": row.flitt_order_id,
        "merchant_id": 1549901,
        "order_status": "approved",
        "response_status": "success",
        "amount": issued.amount,
        "currency": "GEL",
    }
    callback["signature"] = build_signature(callback, sh.SECRET)

    fake.status_gate = asyncio.Event()
    capsys.readouterr()
    tick = asyncio.create_task(reconciler.tick(rctx))
    door = asyncio.create_task(rclient.post("/flitt/callback", json=callback))
    for _ in range(500):  # both status reads are in flight, the charge answer too
        if fake.status_reads() == 2:
            break
        await asyncio.sleep(0.01)
    assert fake.status_reads() == 2
    fake.status_gate.set()
    fake.charge_gate.set()
    await asyncio.gather(tick, door)
    answer = await charge
    assert answer.status_code == 200
    final = await _payment(rctx, row.id)
    assert final.state == "charged"
    assert final.receipt == answer.json()["receipt"]
    assert fake.status_reads() == 2  # the reconciler and the callback each read once
    assert fake.charges() == 1
    assert (await _actions(rctx, row.id)).count("payment_charged") == 1
    err = capsys.readouterr().err
    assert err.count('"charge_finalized"') == 1
    ms = await _set(rctx, issued.mandate_set_id)
    assert (ms.reserved, ms.spent) == (0, issued.amount)
    await sh.ledger_ok(rctx)
    _no_secrets(err, issued.token)


async def _payment_by_token(ctx: AppContext, token_id: str) -> Any:
    async with ctx.engines.read.connect() as conn:
        return (await conn.execute(select(payments).where(payments.c.token_id == token_id))).one()


async def test_crash_between_redeem_and_flitt_call_is_declined_after_restart(
    make_app: Callable[..., Awaitable[FastAPI]],
    real_settings: Any,
    fake: Fake,
    clock: Any,
    capsys: Any,
) -> None:
    first = await _started(get_context(await make_app(real_settings, transport=fake.transport)))
    issued = await _issue(first)
    payment_id = await _crash_after_redeem(first, issued)
    fake.status = "not_found"
    clock.advance(20)
    await reconciler.tick(first)
    assert (await _payment(first, payment_id)).state == "charging"  # under 30 s: stays

    clock.advance(20)
    # The restart: a second app on the same data directory; its start-up tick settles it.
    second = await _started(get_context(await make_app(real_settings, transport=fake.transport)))
    row = await _payment(second, payment_id)
    assert (row.state, row.decline_reason) == ("declined", "psp_not_reached")
    assert fake.charges() == 0
    assert (await _set(second, issued.mandate_set_id)).reserved == 0
    assert await _live(second, issued.payment_request_id) == 0
    await sh.ledger_ok(second)
    _no_secrets(capsys.readouterr().err, issued.token)


async def test_token_issued_before_a_restart_still_redeems(
    make_app: Callable[..., Awaitable[FastAPI]],
    real_settings: Any,
    fake: Fake,
    clock: Any,
    capsys: Any,
) -> None:
    first_app = await make_app(real_settings, transport=fake.transport)
    first = await _started(get_context(first_app))
    issued = await _issue(first)
    other = await _issue(first)
    transport = httpx2.ASGITransport(app=first_app, raise_app_exceptions=False)
    async with httpx2.AsyncClient(transport=transport, base_url="http://localhost:8090") as c:
        first_jwks = (await c.get("/.well-known/jwks.json")).json()

    clock.advance(120)
    second_app = await make_app(real_settings, transport=fake.transport)
    second = await _started(get_context(second_app))
    transport = httpx2.ASGITransport(app=second_app, raise_app_exceptions=False)
    async with httpx2.AsyncClient(transport=transport, base_url="http://localhost:8090") as c:
        answer = await c.post("/shop/v1/charges", headers=AUTH_A, json=issued.body())
        assert answer.status_code == 200
        receipt_keys = [k for k in first_jwks["keys"] if k["ap2_role"] == "receipt"]
        claims = verify_receipt(answer.json()["receipt"], receipt_keys)
        assert isinstance(claims, PaymentReceipt) and claims.amount == issued.amount
        void = await c.post("/shop/v1/tokens/void", headers=AUTH_A, json={"token": other.token})
        assert void.json() == {"token_state": "released"}
    assert (await _set(second, issued.mandate_set_id)).spent == issued.amount
    assert (await _set(second, other.mandate_set_id)).reserved == 0
    await sh.ledger_ok(second)
    _no_secrets(capsys.readouterr().err, issued.token, other.token)


async def test_audit_and_events_hold_no_token(rctx: AppContext, fake: Fake, clock: Any) -> None:
    issued = await _issue(rctx)
    payment_id = await _crash_after_redeem(rctx, issued)
    fake.status, fake.last_amount = "approved", issued.amount
    clock.advance(16)
    await reconciler.tick(rctx)
    assert (await _payment(rctx, payment_id)).state == "charged"
    async with rctx.engines.read.connect() as conn:
        details = [json.dumps(r.detail) for r in await conn.execute(select(audit_log.c.detail))]
    for detail in details:
        _no_secrets(detail, issued.token)
