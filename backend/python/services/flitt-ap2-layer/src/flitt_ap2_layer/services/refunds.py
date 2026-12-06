"""The shop-door refund: reverse a charged payment at Flitt, in full or in part.

Order of commits (part 02, sections 3.3, 3.4, 4, 7; D2 rows 9, 15, 18, 23; D3 rows 20 to 22,
48; the measured Flitt facts in `00-decisions.md`):

1. One write transaction: the `Idempotency-Key` lookup (same key, same body: the stored
   answer rebuilt from the row; same key, other body: 422), the checks (the shop's own
   payment, `charged`, the currency, the amount at most what is left), and the insert of
   the refund `pending` with a fresh id, which is also Flitt's `reverse_id`. The partial
   unique index on `refunds(payment_id)` turns a second non-final refund into 409
   `refund_in_progress`. Commit.
2. Outside any transaction, in a task the handler awaits through `asyncio.shield`, the
   Flitt reverse through `refund_for(payment_simulated=...)`: a simulated payment is always
   refunded by the simulated gateway. A call that ends unclear is sent again, at most twice,
   with the same `reverse_id` (a repeat is idempotent at Flitt, measured).
3. One write transaction with gated statements: `done` adds to `payments.refunded` (the
   payment becomes `refunded` when nothing is left), gives the amount back to the mandate
   set's `spent`, signs the refund record (`Success`) and appends the audit entry; `failed`
   moves no money and stores an `Error` record; an unclear answer leaves `unknown`.
4. The answer is built from the committed refund row: 200 `done`, 202 `pending` or
   `unknown` with `Retry-After: 2`, 502 `refund_failed`.

`settle_refund` finishes a `pending` or `unknown` refund for the reconciler: it reads the
order's status and compares Flitt's `reversal_amount` (the order's total reversed), never
`order_status`, with what this payment has refunded.

Never log or put in an error: a saved-card token, the shop key or any secret.
"""

import asyncio
import uuid
from collections.abc import Mapping
from dataclasses import dataclass, field
from typing import Any

from sqlalchemy import case, literal_column, select, update
from sqlalchemy.engine import RowMapping
from sqlalchemy.exc import IntegrityError
from sqlalchemy.ext.asyncio import AsyncConnection

from ap2_mandates.receipts import (
    STATUS_ERROR,
    STATUS_SUCCESS,
    PaymentReceipt,
    RefundRecord,
    sign_receipt,
    verify_receipt,
)
from flitt_ap2_layer.api import error_codes as ec
from flitt_ap2_layer.api.errors import ApiError
from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db import audit
from flitt_ap2_layer.db.schema import mandate_sets, payments, refunds
from flitt_ap2_layer.flitt.client import FlittGateway
from flitt_ap2_layer.flitt.models import (
    FlittError,
    FlittRejected,
    FlittUnknown,
    FlittUnreachable,
    ReverseOutcome,
    ReverseResult,
)
from flitt_ap2_layer.flitt.wiring import gateways
from flitt_ap2_layer.log import get_logger
from flitt_ap2_layer.registry import Shop

_log = get_logger("flitt_ap2_layer.services.refunds")

# Refund states (part 02, section 3.4; D2 rows 15, 18).
PENDING = "pending"
DONE = "done"
FAILED = "failed"
UNKNOWN = "unknown"
OPEN_STATES = (PENDING, UNKNOWN)

# Payment states this module reads or sets (part 02, section 3.3).
_CHARGED = "charged"
_REFUNDED = "refunded"

RETRY_AFTER_SECONDS = 2  # D3 rows 20, 21
REVERSE_RETRIES = 2  # part 02, section 7: up to 2 retries with the same reverse_id
RETRY_DELAY_SECONDS = 0.5
STATUS_READ_TIMEOUT_SECONDS = 2.5  # part 03, 10.2: the reconciler's status reads
STATUS_READ_RETRIES = 2

ACTION_STARTED = "refund_started"
ACTION_DONE = "refund_done"
ACTION_FAILED = "refund_failed"
ACTION_UNKNOWN = "refund_unknown"

# Reverse tasks by refund id, still running after their handler answered.
_RUNNING: dict[str, asyncio.Task[RowMapping]] = {}


@dataclass(frozen=True, slots=True)
class RefundRequest:
    payment_id: str
    amount: int
    currency: str
    reason: str | None
    idem_key: str
    request_hash: str


@dataclass(frozen=True, slots=True)
class Answer:
    """A success answer (200 or 202); errors are raised as `ApiError`."""

    status: int
    body: dict[str, Any]
    headers: dict[str, str] = field(default_factory=dict)


@dataclass(frozen=True, slots=True)
class _Open:
    """A refund committed as not final, with what its Flitt call and finalize need."""

    refund_id: str
    payment_id: str
    flitt_order_id: str
    mandate_set_id: str
    shop_id: str
    amount: int
    currency: str
    payment_simulated: bool
    receipt: str | None


@dataclass(frozen=True, slots=True)
class _Final:
    state: str
    simulated: bool | None = None  # None: keep the value stored at insert


def new_refund_id() -> str:
    """`rf_` + 32 hex: 35 characters, under Flitt's 50 for `reverse_id`."""
    return f"rf_{uuid.uuid4().hex}"


# ---------------------------------------------------------------------------
# The refund
# ---------------------------------------------------------------------------


async def refund(ctx: AppContext, shop: Shop, request: RefundRequest, *, deadline: float) -> Answer:
    """Run one refund. `deadline` is an `asyncio` loop time. Raises `ApiError` for every
    error answer."""
    started = await _start(ctx, shop, request)
    if isinstance(started, _Open):
        return await _drive(ctx, started, deadline)
    if started["state"] in OPEN_STATES:
        # A repeat of a refund that is not final: wait for its running call, or send the
        # reverse again with the same reverse_id.
        return await _drive(ctx, await _open_of(ctx, started), deadline)
    return answer_for(started)


async def _drive(ctx: AppContext, opened: _Open, deadline: float) -> Answer:
    task = _RUNNING.get(opened.refund_id)
    if task is None:
        task = asyncio.create_task(_run(ctx, opened))
        _RUNNING[opened.refund_id] = task
        task.add_done_callback(lambda _: _RUNNING.pop(opened.refund_id, None))
    remaining = deadline - asyncio.get_running_loop().time()
    try:
        row = await asyncio.wait_for(asyncio.shield(task), max(remaining, 0.0))
    except TimeoutError:
        _log.info("refund_deadline_passed", refund_id=opened.refund_id)
        row = await _read_refund(ctx, opened.refund_id)
    return answer_for(row)


async def _start(ctx: AppContext, shop: Shop, request: RefundRequest) -> _Open | RowMapping:
    """Transaction 1. Returns the new refund, or the stored refund row for a repeat."""
    now = ctx.clock()
    refund_id = new_refund_id()
    try:
        async with ctx.engines.write.begin() as conn:
            stored = (
                (
                    await conn.execute(
                        select(refunds).where(
                            refunds.c.shop_id == shop.id, refunds.c.idem_key == request.idem_key
                        )
                    )
                )
                .mappings()
                .first()
            )
            if stored is not None:
                if stored["request_hash"] != request.request_hash:
                    raise ApiError(
                        422,
                        ec.IDEMPOTENCY_KEY_REUSED,
                        message="the key was used for another request",
                    )
                return stored
            payment = await _payment_row(conn, request.payment_id)
            if payment is None or payment["shop_id"] != shop.id:
                raise ApiError(404, ec.NOT_FOUND, message="no such payment")
            _check_refundable(payment, request)
            simulated = bool(payment["simulated"]) or ctx.settings.flitt_refund_mode == "simulated"
            await conn.execute(
                refunds.insert().values(
                    id=refund_id,
                    payment_id=payment["id"],
                    amount=request.amount,
                    state=PENDING,
                    simulated=int(simulated),
                    shop_id=shop.id,
                    idem_key=request.idem_key,
                    request_hash=request.request_hash,
                    created_at=now,
                )
            )
            detail: dict[str, Any] = {
                "refund_id": refund_id,
                "flitt_order_id": payment["flitt_order_id"],
                "amount": request.amount,
                "currency": request.currency,
                "simulated": simulated,
            }
            if request.reason:
                detail["reason"] = request.reason
            await audit.append(
                conn,
                at=now,
                actor=audit.shop_actor(shop.id),
                action=ACTION_STARTED,
                subject=payment["id"],
                decision=PENDING,
                detail=detail,
            )
    except IntegrityError as exc:
        # The partial unique index: another refund of this payment is not final [R6].
        if "refunds.payment_id" not in str(exc.orig):
            raise
        raise ApiError(
            409,
            ec.REFUND_IN_PROGRESS,
            message="another refund of this payment is not final",
        ) from None
    return _Open(
        refund_id=refund_id,
        payment_id=str(payment["id"]),
        flitt_order_id=str(payment["flitt_order_id"]),
        mandate_set_id=str(payment["mandate_set_id"]),
        shop_id=shop.id,
        amount=request.amount,
        currency=str(payment["currency"]),
        payment_simulated=bool(payment["simulated"]),
        receipt=payment["receipt"],
    )


def _check_refundable(payment: Mapping[str, Any], request: RefundRequest) -> None:
    """409 `not_refundable`: not `charged`, another currency, or more than is left."""
    if payment["state"] != _CHARGED:
        raise ApiError(
            409,
            ec.NOT_REFUNDABLE,
            rule="state",
            message=f"the payment is {payment['state']}, not charged",
        )
    if request.currency != payment["currency"]:
        raise ApiError(
            409,
            ec.NOT_REFUNDABLE,
            rule="currency",
            message="the currency differs from the payment's",
            expected=str(payment["currency"]),
            received=request.currency,
        )
    left = int(payment["amount"]) - int(payment["refunded"])
    if request.amount > left:
        raise ApiError(
            409,
            ec.NOT_REFUNDABLE,
            rule="amount",
            message=f"at most {left} minor units of {payment['currency']} are left to refund",
            expected=f"at most {left} {payment['currency']}",
            received=f"{request.amount} {request.currency}",
        )


async def _open_of(ctx: AppContext, row: Mapping[str, Any]) -> _Open:
    async with ctx.engines.read.connect() as conn:
        payment = await _payment_row(conn, str(row["payment_id"]))
    if payment is None:  # cannot happen: foreign key
        raise RuntimeError("a refund without its payment")
    return _Open(
        refund_id=str(row["id"]),
        payment_id=str(payment["id"]),
        flitt_order_id=str(payment["flitt_order_id"]),
        mandate_set_id=str(payment["mandate_set_id"]),
        shop_id=str(row["shop_id"]),
        amount=int(row["amount"]),
        currency=str(payment["currency"]),
        payment_simulated=bool(payment["simulated"]),
        receipt=payment["receipt"],
    )


async def _run(ctx: AppContext, opened: _Open) -> RowMapping:
    """Steps 2 and 3: the Flitt reverse, then the finalize transaction. Runs shielded."""
    final = await _reverse(ctx, opened)
    return await _finalize(ctx, opened, final)


def _gateway(ctx: AppContext, opened: _Open) -> FlittGateway:
    return gateways(ctx).refund_for(payment_simulated=opened.payment_simulated)


async def _reverse(ctx: AppContext, opened: _Open) -> _Final:
    """The Flitt reverse, sent again at most `REVERSE_RETRIES` times with the same
    `reverse_id` while the call ends unclear."""
    settings = ctx.settings
    gateway = _gateway(ctx, opened)
    backstop = settings.flitt_connect_timeout_seconds + settings.flitt_read_timeout_seconds + 1
    reached = False  # whether any attempt may have reached Flitt
    for attempt in range(REVERSE_RETRIES + 1):
        if attempt:
            await asyncio.sleep(RETRY_DELAY_SECONDS)
        try:
            async with asyncio.timeout(backstop):
                result = await gateway.reverse(
                    order_id=opened.flitt_order_id,
                    amount=opened.amount,
                    reverse_id=opened.refund_id,
                )
        except FlittRejected as exc:
            ctx.health.record_flitt_error(exc, ctx.clock())
            return _Final(FAILED)
        except FlittUnreachable as exc:
            ctx.health.record_flitt_error(exc, ctx.clock())
            continue
        except (FlittUnknown, TimeoutError) as exc:
            ctx.health.record_flitt_error(exc, ctx.clock())
            reached = True
            continue
        return _from_reverse(opened, result)
    # Every attempt refused the connection: nothing reached Flitt, nothing was reversed.
    return _Final(UNKNOWN) if reached else _Final(FAILED)


def _from_reverse(opened: _Open, result: ReverseResult) -> _Final:
    """D3 row 48: `approved` done, `declined` failed, `created`/`processing` pending,
    anything else (a mismatched answer included) unknown."""
    if result.mismatch is not None:
        _log.error(
            "refund_answer_mismatch",
            refund_id=opened.refund_id,
            flitt_order_id=opened.flitt_order_id,
            mismatch=result.mismatch,
        )
    state = {
        ReverseOutcome.DONE: DONE,
        ReverseOutcome.FAILED: FAILED,
        ReverseOutcome.PENDING: PENDING,
    }.get(result.outcome, UNKNOWN)
    return _Final(state, simulated=result.simulated)


async def _finalize(ctx: AppContext, opened: _Open, final: _Final) -> RowMapping:
    """Transaction 3: the gated refund transition and its follow-ups. The loser of a race
    (the handler and the reconciler) re-reads the row and returns it."""
    if final.state == PENDING:
        return await _read_refund(ctx, opened.refund_id)
    now = ctx.clock()
    simulated = await _simulated(ctx, opened, final)
    values: dict[str, Any] = {"state": final.state, "simulated": int(simulated)}
    if final.state in (DONE, FAILED):
        values["record"] = _sign(ctx, opened, final.state, simulated, now)
    # `unknown` is entered only from `pending`; a final state from `pending` or `unknown`.
    sources = (PENDING,) if final.state == UNKNOWN else OPEN_STATES
    async with ctx.engines.write.begin() as conn:
        won = (
            await conn.execute(
                update(refunds)
                .where(refunds.c.id == opened.refund_id, refunds.c.state.in_(sources))
                .values(**values)
                .returning(refunds.c.id)
            )
        ).first()
        if won is None:
            return await _refund_row(conn, opened.refund_id)
        if final.state == DONE:
            moved = (
                await conn.execute(
                    update(payments)
                    .where(
                        payments.c.id == opened.payment_id,
                        payments.c.state == _CHARGED,
                        payments.c.refunded + opened.amount <= payments.c.amount,
                    )
                    .values(
                        refunded=payments.c.refunded + opened.amount,
                        state=_payment_state_after(opened.amount),
                        updated_at=now,
                    )
                    .returning(payments.c.id)
                )
            ).first()
            if moved is None:  # cannot happen: one open refund per payment, checked at insert
                raise RuntimeError("refund statement matched no payment")
            await conn.execute(
                update(mandate_sets)
                .where(mandate_sets.c.id == opened.mandate_set_id)
                .values(spent=mandate_sets.c.spent - opened.amount)
            )
        action = {DONE: ACTION_DONE, FAILED: ACTION_FAILED, UNKNOWN: ACTION_UNKNOWN}[final.state]
        detail: dict[str, Any] = {
            "refund_id": opened.refund_id,
            "flitt_order_id": opened.flitt_order_id,
            "amount": opened.amount,
            "currency": opened.currency,
            "simulated": simulated,
        }
        if final.state in (DONE, FAILED):
            detail["record_id"] = opened.refund_id
        await audit.append(
            conn,
            at=now,
            actor=audit.shop_actor(opened.shop_id),
            action=action,
            subject=opened.payment_id,
            decision=final.state,
            detail=detail,
        )
        row = await _refund_row(conn, opened.refund_id)
    _log.info("refund_finalized", refund_id=opened.refund_id, state=final.state)
    return row


def _payment_state_after(amount: int) -> Any:
    """`refunded` when this refund takes `refunded` up to `amount`, else unchanged."""
    return case(
        (payments.c.refunded + amount == payments.c.amount, _REFUNDED),
        else_=payments.c.state,
    )


async def _simulated(ctx: AppContext, opened: _Open, final: _Final) -> bool:
    if final.simulated is not None:
        return final.simulated
    row = await _read_refund(ctx, opened.refund_id)
    return bool(row["simulated"])


def _sign(ctx: AppContext, opened: _Open, state: str, simulated: bool, now: int) -> str:
    """The refund record (part 03, section 8): `Success` for `done`, `Error` for `failed`."""
    claims = RefundRecord(
        iss=ctx.settings.ap2_issuer,
        iat=now,
        jti=opened.refund_id,
        payment_id=opened.payment_id,
        reference=_reference(ctx, opened.receipt),
        amount=opened.amount,
        currency=opened.currency,
        status=STATUS_SUCCESS if state == DONE else STATUS_ERROR,
        simulated=simulated,
    )
    return sign_receipt(claims, receipt_key=ctx.keys.receipt)


def _reference(ctx: AppContext, receipt: str | None) -> str:
    """The payment receipt's `reference`."""
    if receipt is None:  # cannot happen: a charged payment has a receipt
        raise RuntimeError("a charged payment without a receipt")
    claims = verify_receipt(receipt, ctx.keys.jwks()["keys"])
    if not isinstance(claims, PaymentReceipt):
        raise RuntimeError("the payment's receipt is not a payment receipt")
    return claims.reference


# ---------------------------------------------------------------------------
# Settling a refund that is not final (called by the reconciler)
# ---------------------------------------------------------------------------


async def settle_refund(ctx: AppContext, refund_id: str) -> RowMapping:
    """Finish a `pending` or `unknown` refund from a status read of its order, and return
    the refund row. A final refund is returned as it is.

    Flitt's `reversal_amount` is the order's total reversed (measured). With at most one
    refund of a payment open, the order shows either `refunded + amount` (this reversal
    happened: `done`) or `refunded` (it did not happen yet: the reverse is sent again with
    the same `reverse_id`, which is safe, and its answer is mapped as on the shop door).
    A failed status read or any other value leaves the refund as it is; the next run tries
    again.
    """
    row = await _read_refund(ctx, refund_id)
    if row["state"] not in OPEN_STATES:
        return row
    opened = await _open_of(ctx, row)
    async with ctx.engines.read.connect() as conn:
        payment = await _payment_row(conn, opened.payment_id)
    if payment is None:  # cannot happen: foreign key
        raise RuntimeError("a refund without its payment")
    refunded = int(payment["refunded"])
    gateway = _gateway(ctx, opened)
    status = None
    for attempt in range(STATUS_READ_RETRIES + 1):
        if attempt:
            await asyncio.sleep(RETRY_DELAY_SECONDS)
        try:
            async with asyncio.timeout(STATUS_READ_TIMEOUT_SECONDS + 1):
                status = await gateway.status(
                    opened.flitt_order_id, read_timeout=STATUS_READ_TIMEOUT_SECONDS
                )
            break
        except (FlittError, TimeoutError) as exc:
            ctx.health.record_flitt_error(exc, ctx.clock())
    if status is None:
        return row
    reversed_total = status.reversal_amount or 0
    if status.mismatch is None and reversed_total == refunded + opened.amount:
        return await _finalize(ctx, opened, _Final(DONE, simulated=status.simulated))
    if status.mismatch is None and reversed_total == refunded:
        final = await _reverse(ctx, opened)
        if final.state == FAILED and row["state"] == UNKNOWN:
            # An unclear first call followed by a refused one: still unclear.
            return row
        return await _finalize(ctx, opened, final)
    _log.error(
        "refund_reversal_amount_mismatch",
        refund_id=refund_id,
        flitt_order_id=opened.flitt_order_id,
        reversal_amount=reversed_total,
        expected=refunded + opened.amount,
    )
    return row


# ---------------------------------------------------------------------------
# Answers and reads
# ---------------------------------------------------------------------------


def answer_for(row: Mapping[str, Any]) -> Answer:
    """The refund answer for a refund row; the same for the first call and every repeat.
    Raises `ApiError` for 502 `refund_failed`."""
    state = row["state"]
    refund_id = str(row["id"])
    simulated = bool(row["simulated"])
    if state == DONE:
        return Answer(
            200,
            {
                "refund_id": refund_id,
                "status": DONE,
                "record": row["record"],
                "simulated": simulated,
            },
        )
    if state in OPEN_STATES:
        return Answer(
            202,
            {"refund_id": refund_id, "status": state, "simulated": simulated},
            {"Retry-After": str(RETRY_AFTER_SECONDS)},
        )
    raise ApiError(
        502,
        ec.REFUND_FAILED,
        message="Flitt reported that the reversal failed; nothing was refunded",
        refund_id=refund_id,
        record=row["record"],
        simulated=simulated,
    )


async def refund_list(ctx: AppContext, payment_id: str) -> list[dict[str, Any]]:
    """`refunds` of `GET /shop/v1/payments/{id}` (D3 row 22), oldest first."""
    async with ctx.engines.read.connect() as conn:
        rows = (
            await conn.execute(
                select(refunds.c.id, refunds.c.amount, refunds.c.state)
                .where(refunds.c.payment_id == payment_id)
                .order_by(literal_column("refunds.rowid"))
            )
        ).all()
    return [{"refund_id": r.id, "amount": int(r.amount), "status": r.state} for r in rows]


async def _read_refund(ctx: AppContext, refund_id: str) -> RowMapping:
    async with ctx.engines.read.connect() as conn:
        return await _refund_row(conn, refund_id)


async def _refund_row(conn: AsyncConnection, refund_id: str) -> RowMapping:
    return (await conn.execute(select(refunds).where(refunds.c.id == refund_id))).mappings().one()


async def _payment_row(conn: AsyncConnection, payment_id: str) -> RowMapping | None:
    return (
        (await conn.execute(select(payments).where(payments.c.id == payment_id))).mappings().first()
    )
