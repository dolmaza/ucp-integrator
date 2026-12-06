"""The shop-door charge: redeem a payment token, charge the saved card, finalize, answer.

Order of commits (part 02, sections 1, 3 and 6; D2 rows 16, 17, 26, 30; D3 rows 18, 47):

1. One write transaction: the gated redeem of the token (the first write), the card check
   (a card no longer `saved` declines the payment at once with `card_replaced`), and the
   insert of the payment in `charging` with a fresh Flitt order id. Commit.
2. Outside any transaction, in a task the handler awaits through `asyncio.shield`, the
   Flitt charge with the card's saved-card token. `asyncio.timeout` wraps only Flitt calls.
   A timeout or an unclear answer gets one status read with the time left.
3. One write transaction: the gated finalize, the ledger move, `live=0` on a decline, the
   audit entry and, for `charged`, the signed receipt. Commit.
4. The answer is built from the committed payment row, so a repeat with the same token
   replays the same status and body without calling Flitt again.

Never log or put in an error: the token text (only its first 8 characters), the saved-card
token, the shop key or any secret.
"""

import asyncio
import hashlib
import uuid
from collections.abc import Mapping
from dataclasses import dataclass, field
from typing import Any

from sqlalchemy import select, update
from sqlalchemy.engine import RowMapping
from sqlalchemy.ext.asyncio import AsyncConnection

from ap2_mandates.receipts import STATUS_SUCCESS, PaymentReceipt, reference_of, sign_receipt
from flitt_ap2_layer.api import error_codes as ec
from flitt_ap2_layer.api.errors import ApiError
from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db import audit
from flitt_ap2_layer.db.schema import (
    cards,
    flags,
    mandate_sets,
    payment_requests,
    payment_tokens,
    payments,
)
from flitt_ap2_layer.flitt.models import (
    SIMULATED_DECLINE_REASON,
    ChargeOutcome,
    FlittError,
    FlittRejected,
    FlittUnknown,
    FlittUnreachable,
    OrderResult,
    new_pay_order_id,
)
from flitt_ap2_layer.flitt.wiring import gateways
from flitt_ap2_layer.log import get_logger, short_secret
from flitt_ap2_layer.registry import Shop

_log = get_logger("flitt_ap2_layer.services.charges")

# Payment states (part 02, section 3.3).
CHARGING = "charging"
CHARGED = "charged"
DECLINED = "declined"
NEEDS_REVIEW = "needs_review"
REFUNDED = "refunded"

# Decline reasons (part 02, section 6.1; D2 row 28; D3 row 18).
REASON_CARD_REPLACED = "card_replaced"
REASON_PSP_UNAVAILABLE = "psp_unavailable"
REASON_PSP_NOT_REACHED = "psp_not_reached"
REASON_PSP_REJECTED_PREFIX = "psp_rejected:"

DECLINE_FLAG = "decline_next"  # `flags.name` of the /demo decline switch ('1' armed)

RETRY_AFTER_SECONDS = 2
ORDER_NOT_FOUND_DECLINE_AFTER_SECONDS = 30  # D3 row 47

ACTION_STARTED = "charge_started"
ACTION_CHARGED = "payment_charged"
ACTION_DECLINED = "payment_declined"
ACTION_NEEDS_REVIEW = "payment_needs_review"

# Charge tasks still running after their handler answered (deadline, disconnect).
_RUNNING: set[asyncio.Task[RowMapping]] = set()


@dataclass(frozen=True, slots=True)
class ChargeRequest:
    token: str = field(repr=False)
    checkout_hash: str
    amount: int
    currency: str
    shop_order_ref: str


@dataclass(frozen=True, slots=True)
class Answer:
    """A success answer of the shop door (200 or 202); errors are raised as `ApiError`."""

    status: int
    body: dict[str, Any]
    headers: dict[str, str] = field(default_factory=dict)


@dataclass(frozen=True, slots=True)
class _Started:
    """A payment committed as `charging`, waiting for its Flitt call."""

    payment_id: str
    flitt_order_id: str
    amount: int
    currency: str
    rectoken: str = field(repr=False)
    mandate_set_id: str
    payment_request_id: str
    shop_id: str
    transaction_id: str
    reference: str


@dataclass(frozen=True, slots=True)
class _Final:
    """What the Flitt calls decided for a payment."""

    state: str
    decline_reason: str | None = None
    flitt_payment_id: str | None = None
    flitt_order_status: str | None = None
    rrn: str | None = None
    simulated: bool | None = None  # None: keep the value stored at insert


def token_id_of(token: str) -> str:
    """`payment_tokens.id`: the SHA-256 hex of the token text [R8g]."""
    return hashlib.sha256(token.encode("utf-8")).hexdigest()


def new_payment_id() -> str:
    return f"pay_{uuid.uuid4().hex}"


def status_url(payment_id: str) -> str:
    return f"/shop/v1/payments/{payment_id}"


# ---------------------------------------------------------------------------
# The charge
# ---------------------------------------------------------------------------


async def charge(ctx: AppContext, shop: Shop, request: ChargeRequest, *, deadline: float) -> Answer:
    """Run one charge. `deadline` is an `asyncio` loop time: arrival plus
    `CHARGE_DEADLINE_SECONDS`. Raises `ApiError` for every error answer."""
    redeemed = await _redeem(ctx, shop, request)
    if not isinstance(redeemed, _Started):
        return answer_for(redeemed)
    task = asyncio.create_task(_run(ctx, redeemed, deadline))
    _RUNNING.add(task)
    task.add_done_callback(_RUNNING.discard)
    remaining = deadline - asyncio.get_running_loop().time()
    try:
        row = await asyncio.wait_for(asyncio.shield(task), max(remaining, 0.0))
    except TimeoutError:
        _log.info("charge_deadline_passed", payment_id=redeemed.payment_id)
        return _needs_review_answer(redeemed.payment_id)
    return answer_for(row)


async def _redeem(ctx: AppContext, shop: Shop, request: ChargeRequest) -> _Started | RowMapping:
    """Transaction 1. Returns the started payment, or a payment row that is already final
    (a repeat, or a decline decided without Flitt)."""
    token_id = token_id_of(request.token)
    now = ctx.clock()
    async with ctx.engines.write.begin() as conn:
        redeemed = (
            await conn.execute(
                update(payment_tokens)
                .where(
                    payment_tokens.c.id == token_id,
                    payment_tokens.c.state == "issued",
                    payment_tokens.c.expires_at > now,
                    payment_tokens.c.shop_id == shop.id,
                    payment_tokens.c.transaction_id == request.checkout_hash,
                    payment_tokens.c.amount == request.amount,
                    payment_tokens.c.currency == request.currency,
                )
                .values(state="redeemed", ended_at=now, token_clear=None)
                .returning(
                    payment_tokens.c.payment_request_id,
                    payment_tokens.c.card_id,
                    payment_tokens.c.amount,
                    payment_tokens.c.currency,
                    payment_tokens.c.transaction_id,
                )
            )
        ).first()
        if redeemed is None:
            return await _refusal(conn, shop, request, token_id, now)

        pr = (
            await conn.execute(
                select(
                    payment_requests.c.mandate_set_id,
                    payment_requests.c.closed_digest,
                    payment_requests.c.approval_mandate,
                ).where(payment_requests.c.id == redeemed.payment_request_id)
            )
        ).one()
        card = (
            await conn.execute(
                select(cards.c.state, cards.c.rectoken).where(cards.c.id == redeemed.card_id)
            )
        ).first()
        payment_id = new_payment_id()
        flitt_order_id = new_pay_order_id()
        values: dict[str, Any] = {
            "id": payment_id,
            "token_id": token_id,
            "payment_request_id": redeemed.payment_request_id,
            "mandate_set_id": pr.mandate_set_id,
            "shop_id": shop.id,
            "shop_order_ref": request.shop_order_ref,
            "card_id": redeemed.card_id,
            "flitt_order_id": flitt_order_id,
            "amount": redeemed.amount,
            "currency": redeemed.currency,
            "simulated": int(ctx.settings.flitt_charge_mode == "simulated"),
            "created_at": now,
            "updated_at": now,
        }
        detail = {
            "token": short_secret(request.token),
            "flitt_order_id": flitt_order_id,
            "amount": redeemed.amount,
            "currency": redeemed.currency,
            "shop_order_ref": request.shop_order_ref,
        }
        reason: str | None = None
        if card is None or card.state != "saved" or not card.rectoken:
            reason = REASON_CARD_REPLACED  # the token's card was replaced [R6]
        elif await _take_decline_switch(conn):
            reason = SIMULATED_DECLINE_REASON  # the /demo switch (part 03 10.6)
            values["simulated"] = 1
        if reason is not None:
            # Decline now, no Flitt call [D2 row 26].
            await conn.execute(
                payments.insert().values(**values, state=DECLINED, decline_reason=reason)
            )
            await _release(conn, pr.mandate_set_id, redeemed.payment_request_id, redeemed.amount)
            await audit.append(
                conn,
                at=now,
                actor=audit.shop_actor(shop.id),
                action=ACTION_DECLINED,
                subject=payment_id,
                decision=DECLINED,
                detail={**detail, "decline_reason": reason, "simulated": bool(values["simulated"])},
            )
            row = await _payment(conn, payment_id)
            return row
        if card is None:  # cannot happen: a missing card set `reason` above
            raise RuntimeError("card vanished inside the redeem transaction")
        await conn.execute(payments.insert().values(**values, state=CHARGING))
        await audit.append(
            conn,
            at=now,
            actor=audit.shop_actor(shop.id),
            action=ACTION_STARTED,
            subject=payment_id,
            decision=CHARGING,
            detail=detail,
        )
        rectoken = str(card.rectoken)
    reference = reference_of(pr.approval_mandate) if pr.approval_mandate else str(pr.closed_digest)
    return _Started(
        payment_id=payment_id,
        flitt_order_id=flitt_order_id,
        amount=int(redeemed.amount),
        currency=str(redeemed.currency),
        rectoken=rectoken,
        mandate_set_id=str(pr.mandate_set_id),
        payment_request_id=str(redeemed.payment_request_id),
        shop_id=shop.id,
        transaction_id=str(redeemed.transaction_id),
        reference=reference,
    )


async def _take_decline_switch(conn: AsyncConnection) -> bool:
    """Consume the armed decline switch; the gated UPDATE lets exactly one charge take it."""
    taken = await conn.execute(
        update(flags)
        .where(flags.c.name == DECLINE_FLAG, flags.c.value == "1")
        .values(value="0")
        .returning(flags.c.name)
    )
    return taken.first() is not None


async def _refusal(
    conn: AsyncConnection, shop: Shop, request: ChargeRequest, token_id: str, now: int
) -> RowMapping:
    """The redeem returned no row: read the token to pick the shop-door code, or return the
    stored payment for a repeat (part 02, section 3.1)."""
    token = (
        await conn.execute(select(payment_tokens).where(payment_tokens.c.id == token_id))
    ).first()
    if token is None:
        raise ApiError(404, ec.TOKEN_UNKNOWN, message="no such payment token")
    if token.shop_id != shop.id:
        raise ApiError(403, ec.TOKEN_WRONG_SHOP, message="the token was issued for another shop")
    if token.transaction_id != request.checkout_hash:
        raise ApiError(
            409,
            ec.CHECKOUT_MISMATCH,
            message="checkout_hash differs from the checkout the token was issued for",
        )
    if token.amount != request.amount or token.currency != request.currency:
        raise ApiError(
            409,
            ec.AMOUNT_MISMATCH,
            message=(
                f"the token is for {token.amount} minor units of {token.currency}; "
                f"the request said {request.amount} minor units of {request.currency}"
            ),
            expected=f"{token.amount} {token.currency}",
            received=f"{request.amount} {request.currency}",
        )
    if token.state == "redeemed":
        found = (
            (await conn.execute(select(payments).where(payments.c.token_id == token_id)))
            .mappings()
            .first()
        )
        if found is None:  # cannot happen: redeem and insert commit together
            raise ApiError(409, ec.CHARGE_IN_PROGRESS, message="the first charge is still running")
        return found
    if token.state == "released":
        raise ApiError(409, ec.TOKEN_RELEASED, message="the token was released")
    if token.state == "expired" or token.expires_at <= now:
        raise ApiError(410, ec.TOKEN_EXPIRED, message="the token has expired")
    raise RuntimeError("redeem refused an issued token that matches")


async def _run(ctx: AppContext, started: _Started, deadline: float) -> RowMapping:
    """Steps 3 to 5: the Flitt calls, then the finalize transaction. Runs shielded."""
    final = await _call_flitt(ctx, started, deadline)
    return await _finalize(ctx, started, final)


async def _call_flitt(ctx: AppContext, started: _Started, deadline: float) -> _Final:
    """The Flitt charge, then at most one status read. Never retried."""
    settings = ctx.settings
    gateway = gateways(ctx).charge
    loop = asyncio.get_running_loop()
    sent_at = ctx.clock()
    # The client's own timeouts (2 s connect, 5 s read) end the call first; this bound only
    # backs them up, so the shielded task always reaches its finalize (D2 row 30).
    backstop = settings.flitt_connect_timeout_seconds + settings.flitt_read_timeout_seconds + 1
    result: OrderResult | None = None
    try:
        async with asyncio.timeout(backstop):
            result = await gateway.recurring(
                order_id=started.flitt_order_id, amount=started.amount, rectoken=started.rectoken
            )
    except FlittRejected as exc:
        ctx.health.record_flitt_error(exc, ctx.clock())
        return _Final(DECLINED, decline_reason=f"{REASON_PSP_REJECTED_PREFIX}{exc.code}")
    except FlittUnreachable as exc:
        ctx.health.record_flitt_error(exc, ctx.clock())
        return _Final(DECLINED, decline_reason=REASON_PSP_UNAVAILABLE)
    except (FlittUnknown, TimeoutError) as exc:
        ctx.health.record_flitt_error(exc, ctx.clock())

    if result is not None:
        decided = _from_answer(result, started, sent_at=sent_at, now=ctx.clock(), status=False)
        if decided is not None:
            return decided

    remaining = deadline - loop.time()
    if remaining <= 0:
        return _Final(NEEDS_REVIEW)
    try:
        async with asyncio.timeout(remaining):
            status = await gateway.status(
                started.flitt_order_id, expected_amount=started.amount, read_timeout=remaining
            )
    except (FlittError, TimeoutError) as exc:
        ctx.health.record_flitt_error(exc, ctx.clock())
        return _Final(NEEDS_REVIEW)
    decided = _from_answer(status, started, sent_at=sent_at, now=ctx.clock(), status=True)
    return decided if decided is not None else _Final(NEEDS_REVIEW)


def _from_answer(
    result: OrderResult, started: _Started, *, sent_at: int, now: int, status: bool
) -> _Final | None:
    """Map one Flitt answer (part 03, 10.3). None: not final, read the status."""
    if result.outcome == ChargeOutcome.APPROVED:
        if result.order_id == started.flitt_order_id and result.amount == started.amount:
            return _Final(
                CHARGED,
                flitt_payment_id=result.payment_id,
                flitt_order_status=result.order_status,
                rrn=result.rrn,
                simulated=result.simulated,
            )
        _mismatch(started, "order_id" if result.order_id != started.flitt_order_id else "amount")
        return _Final(NEEDS_REVIEW, flitt_order_status=result.order_status)
    if result.outcome == ChargeOutcome.DECLINED:
        reason = SIMULATED_DECLINE_REASON if result.simulated else (result.order_status or DECLINED)
        return _Final(
            DECLINED,
            decline_reason=reason,
            flitt_order_status=result.order_status,
            simulated=result.simulated,
        )
    if result.outcome == ChargeOutcome.NEEDS_REVIEW and result.mismatch is not None:
        _mismatch(started, result.mismatch)
        return _Final(NEEDS_REVIEW, flitt_order_status=result.order_status)
    if status and result.outcome == ChargeOutcome.NOT_FOUND:
        if now - sent_at >= ORDER_NOT_FOUND_DECLINE_AFTER_SECONDS:
            return _Final(DECLINED, decline_reason=REASON_PSP_NOT_REACHED)
        return _Final(NEEDS_REVIEW)
    if status:
        return _Final(NEEDS_REVIEW, flitt_order_status=result.order_status)
    return None


def _mismatch(started: _Started, what: str) -> None:
    _log.error(
        "charge_answer_mismatch",
        payment_id=started.payment_id,
        flitt_order_id=started.flitt_order_id,
        mismatch=what,
    )


async def _finalize(ctx: AppContext, started: _Started, final: _Final) -> RowMapping:
    """Transaction 2: the gated finalize and its follow-ups. The loser of a race re-reads
    the row and returns it."""
    now = ctx.clock()
    values: dict[str, Any] = {
        "state": final.state,
        "decline_reason": final.decline_reason,
        "flitt_payment_id": final.flitt_payment_id,
        "flitt_order_status": final.flitt_order_status,
        "rrn": final.rrn,
        "updated_at": now,
    }
    if final.simulated is not None:
        values["simulated"] = int(final.simulated)
    receipt: str | None = None
    if final.state == CHARGED:
        receipt = _sign(ctx, started, final, now)
        values["receipt"] = receipt
    # `needs_review` is entered only from `charging`; a final state also from `needs_review`.
    sources = (CHARGING,) if final.state == NEEDS_REVIEW else (CHARGING, NEEDS_REVIEW)
    async with ctx.engines.write.begin() as conn:
        won = (
            await conn.execute(
                update(payments)
                .where(payments.c.id == started.payment_id, payments.c.state.in_(sources))
                .values(**values)
                .returning(payments.c.id)
            )
        ).first()
        if won is None:
            return await _payment(conn, started.payment_id)
        if final.state == CHARGED:
            await conn.execute(
                update(mandate_sets)
                .where(mandate_sets.c.id == started.mandate_set_id)
                .values(
                    reserved=mandate_sets.c.reserved - started.amount,
                    spent=mandate_sets.c.spent + started.amount,
                )
            )
        elif final.state == DECLINED:
            await _release(conn, started.mandate_set_id, started.payment_request_id, started.amount)
        action = {
            CHARGED: ACTION_CHARGED,
            DECLINED: ACTION_DECLINED,
            NEEDS_REVIEW: ACTION_NEEDS_REVIEW,
        }[final.state]
        detail: dict[str, Any] = {
            "flitt_order_id": started.flitt_order_id,
            "amount": started.amount,
            "currency": started.currency,
        }
        if final.decline_reason is not None:
            detail["decline_reason"] = final.decline_reason
        if receipt is not None:
            detail["receipt_id"] = started.payment_id
        row = await _payment(conn, started.payment_id)
        detail["simulated"] = bool(row["simulated"])
        await audit.append(
            conn,
            at=now,
            actor=audit.shop_actor(started.shop_id),
            action=action,
            subject=started.payment_id,
            decision=final.state,
            detail=detail,
        )
    _log.info("charge_finalized", payment_id=started.payment_id, state=final.state)
    return row


def _sign(ctx: AppContext, started: _Started, final: _Final, now: int) -> str:
    simulated = (
        final.simulated
        if final.simulated is not None
        else ctx.settings.flitt_charge_mode == "simulated"
    )
    claims = PaymentReceipt(
        status=STATUS_SUCCESS,
        iss=ctx.settings.ap2_issuer,
        iat=now,
        reference=started.reference,
        payment_id=started.payment_id,
        psp_confirmation_id=final.flitt_payment_id,
        network_confirmation_id=final.rrn,
        jti=started.payment_id,
        transaction_id=started.transaction_id,
        amount=started.amount,
        currency=started.currency,
        payee_id=started.shop_id,
        simulated=simulated,
    )
    return sign_receipt(claims, receipt_key=ctx.keys.receipt)


async def _release(
    conn: AsyncConnection, mandate_set_id: str, payment_request_id: str, amount: int
) -> None:
    """A declined payment: release its reservation and end the request's `live` hold."""
    await conn.execute(
        update(mandate_sets)
        .where(mandate_sets.c.id == mandate_set_id)
        .values(reserved=mandate_sets.c.reserved - amount)
    )
    await conn.execute(
        update(payment_requests).where(payment_requests.c.id == payment_request_id).values(live=0)
    )


async def _payment(conn: AsyncConnection, payment_id: str) -> RowMapping:
    return (
        (await conn.execute(select(payments).where(payments.c.id == payment_id))).mappings().one()
    )


# ---------------------------------------------------------------------------
# Answers, built from the committed row
# ---------------------------------------------------------------------------


def _needs_review_answer(payment_id: str) -> Answer:
    return Answer(
        202,
        {"status": NEEDS_REVIEW, "payment_id": payment_id, "status_url": status_url(payment_id)},
        {"Retry-After": str(RETRY_AFTER_SECONDS)},
    )


def answer_for(row: Mapping[str, Any]) -> Answer:
    """The charge answer for a payment row; the same for the first call and every repeat.
    Raises `ApiError` for 402, 409 and 502."""
    state = row["state"]
    payment_id = str(row["id"])
    simulated = bool(row["simulated"])
    if state in (CHARGED, REFUNDED):
        return Answer(
            200,
            {
                "payment_id": payment_id,
                "status": CHARGED,
                "receipt": row["receipt"],
                "simulated": simulated,
            },
        )
    if state == NEEDS_REVIEW:
        return _needs_review_answer(payment_id)
    if state == CHARGING:
        raise ApiError(
            409,
            ec.CHARGE_IN_PROGRESS,
            message="the first charge with this token is still running",
            payment_id=payment_id,
        )
    reason = str(row["decline_reason"] or DECLINED)
    if reason.startswith(REASON_PSP_REJECTED_PREFIX):
        code = reason.removeprefix(REASON_PSP_REJECTED_PREFIX)
        raise ApiError(
            502,
            ec.PSP_ERROR,
            message=f"Flitt rejected the charge request (Flitt code {code})",
            psp_code=code,
        )
    if reason == REASON_PSP_UNAVAILABLE:
        raise ApiError(
            502, ec.PSP_UNAVAILABLE, message="Flitt refused the connection; nothing was sent"
        )
    raise ApiError(
        402,
        ec.CHARGE_DECLINED,
        message="The payment was declined",
        payment_id=payment_id,
        decline_reason=reason,
        simulated=simulated,
    )


# ---------------------------------------------------------------------------
# Payment status read
# ---------------------------------------------------------------------------


async def payment_view(ctx: AppContext, shop: Shop, payment_id: str) -> dict[str, Any]:
    """`GET /shop/v1/payments/{id}`: the row's real state (D3 row 19); 404 for another
    shop's payment or an unknown id."""
    async with ctx.engines.read.connect() as conn:
        row = (
            (await conn.execute(select(payments).where(payments.c.id == payment_id)))
            .mappings()
            .first()
        )
    if row is None or row["shop_id"] != shop.id:
        raise ApiError(404, ec.NOT_FOUND, message="no such payment")
    body: dict[str, Any] = {"payment_id": row["id"], "status": row["state"]}
    if row["receipt"] is not None:
        body["receipt"] = row["receipt"]
    if row["state"] == DECLINED:
        body["decline_reason"] = row["decline_reason"]
    body["simulated"] = bool(row["simulated"])
    body["refunded"] = int(row["refunded"])
    body["refunds"] = []  # filled by the refund task
    return body
