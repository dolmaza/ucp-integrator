"""The reconciler: the background tick that expires and settles the ledger's open rows.

Part 02, sections 3 and 6.2; D2 rows 15, 20, 21, 29; D3 row 47; N16f, N16o, R2, R10.

`tick(ctx)` runs every `RECONCILER_INTERVAL_SECONDS` (and once at start, through
`loops.background_ticks`). Each step runs in its own `try` and its own short write
transaction, so one failing step never stops the others:

1. expire tokens (`payment_requests.expire_tokens`: reservation back, `live=0`);
2. expire approvals (`pending_approval` past `approval_expires_at` becomes `refused`,
   reason `approval_expired` in `message`, `live=0`, nothing released);
3. expire proposals (`proposed` past `expires_at` becomes `expired`);
4. expire pending cards (`cards.expire_pending_cards`);
5. settle payments in `charging` (older than 15 s) and `needs_review` (last written over
   15 s ago), by one Flitt status
   read each (2.5 s, up to 2 retries 0.5 s apart), through the charge's own finalize;
6. run the refund settle hooks in `REFUND_SETTLERS`.

`ctx.health.reconciler_last_run` is set only when every step finished without raising, so
a step that keeps failing turns `/healthz` to 503 after two minutes [Q6].

A payment is moved only to a final state, and only on Flitt's positive answer: approved with
our order id and amount (`charged`), declined or expired (`declined`), or "order not found"
read at least 30 seconds after the charge was sent (`declined`, `psp_not_reached`). A failed
or timed-out read, an unknown status, a mismatch, or "not found" before 30 s leave the row as
it is [R2].
"""

import asyncio
from collections.abc import Awaitable, Callable
from typing import Any

from sqlalchemy import and_, or_, select, update
from sqlalchemy.ext.asyncio import AsyncConnection

from ap2_mandates.receipts import reference_of
from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db import audit
from flitt_ap2_layer.db.schema import payment_requests, payments, proposals
from flitt_ap2_layer.flitt.models import (
    FlittError,
    FlittRejected,
    FlittUnknown,
    FlittUnreachable,
    OrderResult,
)
from flitt_ap2_layer.flitt.wiring import gateways
from flitt_ap2_layer.log import get_logger
from flitt_ap2_layer.services import cards as card_service
from flitt_ap2_layer.services import payment_requests as pr_service
from flitt_ap2_layer.services.charges import (
    CHARGED,
    CHARGING,
    DECLINED,
    NEEDS_REVIEW,
    _finalize,
    _from_answer,
    _Started,
)

_log = get_logger("flitt_ap2_layer.services.reconciler")

type Step = Callable[[AppContext], Awaitable[object]]

# Skip `charging` payments younger than this [N16f]. The same quiet period follows the
# charge path's own last write to a `needs_review` payment (it has just read the status).
CHARGING_MIN_AGE_SECONDS = 15
POLL_WINDOW_SECONDS = 24 * 3600  # then by hand: the README says to look in Flitt's portal
STATUS_READ_TIMEOUT_SECONDS = 2.5
STATUS_RETRIES = 2
STATUS_RETRY_DELAY_SECONDS = 0.5

APPROVAL_EXPIRED = "approval_expired"  # stored in `payment_requests.message` (as T15b)
ACTION_APPROVAL_EXPIRED = "approval_expired"
ACTION_PROPOSAL_EXPIRED = "proposal_expired"

type RefundSettler = Callable[[AppContext], Awaitable[None]]

REFUND_SETTLERS: list[RefundSettler] = []
"""Hook for the refund task: each `async (ctx) -> None` settles every `pending` or `unknown`
refund by a status read (`refunds.settle_refund` per refund). The orchestrating session
appends one after both merges; each runs in its own `try` at the end of every tick."""


# ---------------------------------------------------------------------------
# The tick
# ---------------------------------------------------------------------------


async def tick(ctx: AppContext) -> None:
    """One reconciler run. Never raises for a failing step; logs it and goes on."""
    steps: list[tuple[str, Step]] = [
        ("expire_tokens", expire_tokens),
        ("expire_approvals", expire_approvals),
        ("expire_proposals", expire_proposals),
        ("expire_pending_cards", card_service.expire_pending_cards),
        ("settle_payments", settle_payments),
    ]
    steps += [(getattr(s, "__name__", "refund_settler"), s) for s in REFUND_SETTLERS]
    ok = True
    for name, step in steps:
        try:
            await step(ctx)
        except Exception as exc:
            ok = False
            _log.error("reconciler_step_failed", step=name, error=type(exc).__name__)
    if ok:
        ctx.health.reconciler_last_run = ctx.clock()


async def expire_tokens(ctx: AppContext) -> int:
    async with ctx.engines.write.begin() as conn:
        return await pr_service.expire_tokens(conn, ctx.clock())


async def expire_approvals(ctx: AppContext) -> int:
    """The approval-expiry step in its own write transaction."""
    async with ctx.engines.write.begin() as conn:
        return await _expire_approvals(conn, ctx.clock())


async def _expire_approvals(conn: AsyncConnection, now: int) -> int:
    """`pending_approval` past `approval_expires_at` becomes `refused`, `live=0`,
    `message='approval_expired'`, one system audit entry each; nothing is released
    (D2 row 21). Same effect as T19's `approvals.expire_approvals(conn, now)`: after both
    merges this body becomes `return await approvals.expire_approvals(conn, now)`."""
    rows = (
        await conn.execute(
            update(payment_requests)
            .where(
                payment_requests.c.state == pr_service.PENDING,
                payment_requests.c.approval_expires_at <= now,
            )
            .values(state=pr_service.REFUSED, decided_at=now, live=0, message=APPROVAL_EXPIRED)
            .returning(payment_requests.c.id)
        )
    ).all()
    for row in rows:
        await audit.append(
            conn,
            at=now,
            actor=audit.ACTOR_SYSTEM,
            action=ACTION_APPROVAL_EXPIRED,
            subject=row.id,
            decision=pr_service.REFUSED,
            detail={"reason": APPROVAL_EXPIRED},
        )
    return len(rows)


async def expire_proposals(ctx: AppContext) -> int:
    """`proposed` past `expires_at` becomes `expired` (D2 row 15; the statement of T14)."""
    now = ctx.clock()
    async with ctx.engines.write.begin() as conn:
        rows = (
            await conn.execute(
                update(proposals)
                .where(proposals.c.state == "proposed", proposals.c.expires_at <= now)
                .values(state="expired")
                .returning(proposals.c.id)
            )
        ).all()
        for row in rows:
            await audit.append(
                conn,
                at=now,
                actor=audit.ACTOR_SYSTEM,
                action=ACTION_PROPOSAL_EXPIRED,
                subject=row.id,
                decision="expired",
            )
    return len(rows)


# ---------------------------------------------------------------------------
# Payments
# ---------------------------------------------------------------------------


async def settle_payments(ctx: AppContext) -> int:
    """Read the status of every open payment the loop may touch; returns how many became
    final. One payment's failure is logged and does not stop the others."""
    now = ctx.clock()
    async with ctx.engines.read.connect() as conn:
        ids = [
            str(r.id)
            for r in await conn.execute(
                select(payments.c.id)
                .where(
                    or_(
                        and_(
                            payments.c.state == NEEDS_REVIEW,
                            payments.c.updated_at <= now - CHARGING_MIN_AGE_SECONDS,
                        ),
                        and_(
                            payments.c.state == CHARGING,
                            payments.c.created_at <= now - CHARGING_MIN_AGE_SECONDS,
                        ),
                    ),
                    payments.c.created_at > now - POLL_WINDOW_SECONDS,
                )
                .order_by(payments.c.created_at)
            )
        ]
    settled = 0
    for payment_id in ids:
        try:
            state = await settle_payment(ctx, payment_id)
        except Exception as exc:
            _log.error("reconciler_payment_failed", payment_id=payment_id, error=type(exc).__name__)
            continue
        if state in (CHARGED, DECLINED):
            settled += 1
    return settled


async def settle_payment_order(ctx: AppContext, order_id: str) -> str | None:
    """For a callback: settle our payment with this Flitt order id if it is not final.
    None when the order is not one of our open payments (no status read)."""
    async with ctx.engines.read.connect() as conn:
        payment_id = (
            await conn.execute(
                select(payments.c.id).where(
                    payments.c.flitt_order_id == order_id,
                    payments.c.state.in_((CHARGING, NEEDS_REVIEW)),
                )
            )
        ).scalar_one_or_none()
    if payment_id is None:
        return None
    return await settle_payment(ctx, str(payment_id))


async def settle_payment(ctx: AppContext, payment_id: str) -> str:
    """One status read for an open payment, then the charge's own gated finalize when the
    answer is final. Returns the payment's state afterwards."""
    async with ctx.engines.read.connect() as conn:
        row = (
            await conn.execute(
                select(
                    payments.c.state,
                    payments.c.flitt_order_id,
                    payments.c.amount,
                    payments.c.currency,
                    payments.c.mandate_set_id,
                    payments.c.payment_request_id,
                    payments.c.shop_id,
                    payments.c.simulated,
                    payments.c.created_at,
                    payment_requests.c.transaction_id,
                    payment_requests.c.approval_mandate,
                    payment_requests.c.closed_digest,
                )
                .join(payment_requests, payment_requests.c.id == payments.c.payment_request_id)
                .where(payments.c.id == payment_id)
            )
        ).one()
    if row.state not in (CHARGING, NEEDS_REVIEW):
        return str(row.state)
    result = await _read_status(ctx, row)
    if result is None:
        return str(row.state)
    started = _Started(
        payment_id=payment_id,
        flitt_order_id=str(row.flitt_order_id),
        amount=int(row.amount),
        currency=str(row.currency),
        rectoken="",  # no charge is sent from here
        mandate_set_id=str(row.mandate_set_id),
        payment_request_id=str(row.payment_request_id),
        shop_id=str(row.shop_id),
        transaction_id=str(row.transaction_id),
        reference=(
            reference_of(row.approval_mandate) if row.approval_mandate else str(row.closed_digest)
        ),
    )
    final = _from_answer(result, started, sent_at=int(row.created_at), now=ctx.clock(), status=True)
    if final is None or final.state == NEEDS_REVIEW:
        return str(row.state)  # not a positive answer: leave it as it is [R2]
    done = await _finalize(ctx, started, final)
    return str(done["state"])


async def _read_status(ctx: AppContext, row: Any) -> OrderResult | None:
    """A read-only status call with its retries; None when no answer came."""
    gw = gateways(ctx)
    gateway = gw.simulated if row.simulated else gw.charge
    backstop = ctx.settings.flitt_connect_timeout_seconds + STATUS_READ_TIMEOUT_SECONDS + 1
    for attempt in range(STATUS_RETRIES + 1):
        if attempt:
            await asyncio.sleep(STATUS_RETRY_DELAY_SECONDS)
        try:
            async with asyncio.timeout(backstop):
                return await gateway.status(
                    str(row.flitt_order_id),
                    expected_amount=int(row.amount),
                    read_timeout=STATUS_READ_TIMEOUT_SECONDS,
                )
        except FlittRejected as exc:  # a definite failure that is not "order not found"
            ctx.health.record_flitt_error(exc, ctx.clock())
            break
        except (FlittUnknown, FlittUnreachable, TimeoutError) as exc:
            ctx.health.record_flitt_error(exc, ctx.clock())
        except FlittError as exc:
            ctx.health.record_flitt_error(exc, ctx.clock())
            break
    _log.warning("reconciler_status_unread", flitt_order_id=str(row.flitt_order_id))
    return None
