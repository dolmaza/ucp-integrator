"""Card saves and every card state change (part 02, sections 3.5 and 7; part 03, 10.2).

States: `pending`, `saved`, `failed`, `expired`. Each change runs in its own
`async with ctx.engines.write.begin()` (BEGIN IMMEDIATE) with a gated
`UPDATE … WHERE state=… RETURNING` and its audit entry; no Flitt call runs inside a
transaction. A card is saved only from a signed status read of its save order [N16c]; the
`/card/return` POST, the callback and the pending card page only trigger that read.

The saved-card token (`rectoken`) is written to `cards.rectoken` and nowhere else: it is
never returned by `card_view`, logged, audited or put in an error.
"""

import json
import uuid
from dataclasses import dataclass

from sqlalchemy import Row, literal_column, select, update
from sqlalchemy.ext.asyncio import AsyncConnection

from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db import audit
from flitt_ap2_layer.db.schema import audit_log, cards
from flitt_ap2_layer.flitt.models import (
    SAVE_AMOUNT,
    SAVE_LIFETIME_SECONDS,
    ChargeOutcome,
    FlittError,
    FlittRejected,
    FlittUnreachable,
    SavedCard,
    new_save_order_id,
    simulated_card_order_id,
)
from flitt_ap2_layer.flitt.wiring import gateways
from flitt_ap2_layer.log import get_logger

PENDING = "pending"
SAVED = "saved"
FAILED = "failed"
EXPIRED = "expired"

ACTION_STARTED = "card_save_started"
ACTION_SAVED = "card_saved"
ACTION_FAILED = "card_save_failed"
ACTION_EXPIRED = "card_save_expired"

NO_CARD_RETURNED = "Flitt approved the check but did not return a saved card."
DECLINED = "Flitt declined the card check."
ORDER_EXPIRED = "The Flitt page expired before the card was entered."
UNREACHABLE = "Flitt could not be reached. Nothing was charged. Try again."
NO_ANSWER = "Flitt did not answer in time. Try again."

_log = get_logger("flitt_ap2_layer.services.cards")


class _Lost(Exception):
    """The gated statement matched no row: roll the transaction back."""


@dataclass(frozen=True, slots=True)
class CardRow:
    """A card as pages show it. No token."""

    id: str
    flitt_order_id: str
    state: str
    masked_card: str | None
    card_type: str | None
    simulated: bool
    created_at: int
    saved_at: int | None


@dataclass(frozen=True, slots=True)
class CardView:
    """What `/card` shows: the saved card, the newest card row, and why the newest failed."""

    saved: CardRow | None
    latest: CardRow | None
    failure_reason: str | None


@dataclass(frozen=True, slots=True)
class SaveStart:
    """Outcome of pressing "Save a card": go to `checkout_url` (real), or `state` says the
    card is already `saved` (simulated) or `failed` (with `failure_reason`)."""

    card_id: str
    state: str
    checkout_url: str | None = None
    failure_reason: str | None = None


def new_card_id() -> str:
    return f"card_{uuid.uuid4().hex}"


_VIEW_COLUMNS = (
    cards.c.id,
    cards.c.flitt_order_id,
    cards.c.state,
    cards.c.masked_card,
    cards.c.card_type,
    cards.c.simulated,
    cards.c.created_at,
    cards.c.saved_at,
)


def _card_row(row: Row) -> CardRow:
    return CardRow(
        id=row.id,
        flitt_order_id=row.flitt_order_id,
        state=row.state,
        masked_card=row.masked_card,
        card_type=row.card_type,
        simulated=bool(row.simulated),
        created_at=row.created_at,
        saved_at=row.saved_at,
    )


async def _failure_reason(conn: AsyncConnection, card_id: str) -> str | None:
    row = (
        await conn.execute(
            select(audit_log.c.detail)
            .where(audit_log.c.subject == card_id, audit_log.c.action == ACTION_FAILED)
            .order_by(audit_log.c.seq.desc())
            .limit(1)
        )
    ).first()
    if row is None:
        return None
    reason = json.loads(row.detail).get("reason")
    return reason if isinstance(reason, str) else None


async def card_view(ctx: AppContext) -> CardView:
    """Read the card page's data (read engine)."""
    async with ctx.engines.read.connect() as conn:
        saved = (await conn.execute(select(*_VIEW_COLUMNS).where(cards.c.state == SAVED))).first()
        latest = (
            await conn.execute(
                select(*_VIEW_COLUMNS)
                .order_by(cards.c.created_at.desc(), literal_column("rowid").desc())
                .limit(1)
            )
        ).first()
        reason = None
        if latest is not None and latest.state == FAILED:
            reason = await _failure_reason(conn, latest.id)
    return CardView(
        saved=None if saved is None else _card_row(saved),
        latest=None if latest is None else _card_row(latest),
        failure_reason=reason,
    )


async def pending_card_for_order(ctx: AppContext, order_id: str) -> str | None:
    """The id of our `pending` card with this save order, or None (not ours, or final)."""
    async with ctx.engines.read.connect() as conn:
        row = (
            await conn.execute(
                select(cards.c.id).where(
                    cards.c.flitt_order_id == order_id, cards.c.state == PENDING
                )
            )
        ).first()
    return None if row is None else str(row.id)


# -- transitions -------------------------------------------------------------------


async def _expire_saved(conn: AsyncConnection, *, keep: str) -> list[str]:
    """saved → expired for the card being replaced (it must leave `saved` before the new
    card enters it: one saved card at a time, by the partial unique index)."""
    rows = await conn.execute(
        update(cards)
        .where(cards.c.state == SAVED, cards.c.id != keep)
        .values(state=EXPIRED)
        .returning(cards.c.id)
    )
    return [str(r.id) for r in rows]


async def _insert_pending(ctx: AppContext, card_id: str, order_id: str) -> None:
    """(new) → pending, with the save order's id."""
    now = ctx.clock()
    async with ctx.engines.write.begin() as conn:
        await conn.execute(
            cards.insert().values(
                id=card_id, flitt_order_id=order_id, state=PENDING, simulated=0, created_at=now
            )
        )
        await audit.append(
            conn,
            at=now,
            actor=audit.ACTOR_USER,
            action=ACTION_STARTED,
            subject=card_id,
            detail={"flitt_order_id": order_id},
        )


async def _insert_simulated_saved(
    ctx: AppContext, card_id: str, order_id: str, card: SavedCard
) -> None:
    """(new) → saved with `simulated=1`, replacing any saved card [Q7, D2 row 5]."""
    now = ctx.clock()
    async with ctx.engines.write.begin() as conn:
        replaced = await _expire_saved(conn, keep=card_id)
        await conn.execute(
            cards.insert().values(
                id=card_id,
                flitt_order_id=order_id,
                state=SAVED,
                rectoken=card.rectoken,
                rectoken_lifetime=card.rectoken_lifetime,
                masked_card=card.masked_card,
                simulated=1,
                created_at=now,
                saved_at=now,
            )
        )
        await audit.append(
            conn,
            at=now,
            actor=audit.ACTOR_USER,
            action=ACTION_SAVED,
            subject=card_id,
            decision=SAVED,
            detail={"simulated": True, "masked_card": card.masked_card, "replaced": replaced},
        )
    ctx.health.card_saved = True
    _log.info("card_saved", card_id=card_id, simulated=True, replaced=replaced)


async def save_from_status(ctx: AppContext, card_id: str, card: SavedCard) -> bool:
    """pending → saved, from a signed status answer; the old saved card expires in the
    same transaction. False when the card was no longer `pending` (nothing changes)."""
    now = ctx.clock()
    try:
        async with ctx.engines.write.begin() as conn:
            replaced = await _expire_saved(conn, keep=card_id)
            saved = (
                await conn.execute(
                    update(cards)
                    .where(cards.c.id == card_id, cards.c.state == PENDING)
                    .values(
                        state=SAVED,
                        rectoken=card.rectoken,
                        rectoken_lifetime=card.rectoken_lifetime,
                        masked_card=card.masked_card,
                        saved_at=now,
                    )
                    .returning(cards.c.id)
                )
            ).first()
            if saved is None:
                raise _Lost
            await audit.append(
                conn,
                at=now,
                actor=audit.ACTOR_FLITT,
                action=ACTION_SAVED,
                subject=card_id,
                decision=SAVED,
                detail={"simulated": False, "masked_card": card.masked_card, "replaced": replaced},
            )
    except _Lost:
        return False
    ctx.health.card_saved = True
    _log.info("card_saved", card_id=card_id, simulated=False, replaced=replaced)
    return True


async def fail(ctx: AppContext, card_id: str, reason: str, *, actor: str) -> bool:
    """pending → failed, with the reason the card page shows (kept in the audit entry,
    since `cards` has no reason column). False when the card was no longer `pending`."""
    now = ctx.clock()
    async with ctx.engines.write.begin() as conn:
        failed = (
            await conn.execute(
                update(cards)
                .where(cards.c.id == card_id, cards.c.state == PENDING)
                .values(state=FAILED)
                .returning(cards.c.id)
            )
        ).first()
        if failed is None:
            return False
        await audit.append(
            conn,
            at=now,
            actor=actor,
            action=ACTION_FAILED,
            subject=card_id,
            decision=FAILED,
            detail={"reason": reason},
        )
    _log.info("card_save_failed", card_id=card_id)
    return True


async def expire_pending_cards(ctx: AppContext) -> list[str]:
    """pending → expired for every card whose save order is older than its 1800-second
    lifetime [N16f]. For the reconciler (T21) to call each tick."""
    now = ctx.clock()
    async with ctx.engines.write.begin() as conn:
        rows = await conn.execute(
            update(cards)
            .where(cards.c.state == PENDING, cards.c.created_at <= now - SAVE_LIFETIME_SECONDS)
            .values(state=EXPIRED)
            .returning(cards.c.id)
        )
        expired = [str(r.id) for r in rows]
        for card_id in expired:
            await audit.append(
                conn,
                at=now,
                actor=audit.ACTOR_SYSTEM,
                action=ACTION_EXPIRED,
                subject=card_id,
                decision=EXPIRED,
            )
    return expired


# -- flows ---------------------------------------------------------------------------


def _reason_of(exc: FlittError) -> str:
    """The sentence the card page shows for a Flitt error; Flitt's own message for a
    refusal [N16g]."""
    if isinstance(exc, FlittRejected):
        text = exc.message.strip() or "Flitt refused the card save."
        return f"{text} (Flitt code {exc.code})"
    if isinstance(exc, FlittUnreachable):
        return UNREACHABLE
    return NO_ANSWER


async def start_save(ctx: AppContext) -> SaveStart:
    """ "Save a card" or "Replace card".

    Simulated card mode: the labelled simulated card is saved at once [Q7].
    Real card mode: the `pending` row is committed, then the Flitt save order is created;
    the caller sends the browser to `checkout_url`. A Flitt error marks the card `failed`.
    """
    card_id = new_card_id()
    gateway = gateways(ctx).card
    if ctx.settings.flitt_card_mode == "simulated":
        order_id = simulated_card_order_id(card_id)
        order = await gateway.create_save_order(order_id)
        if order.card is None:
            raise RuntimeError("the simulated gateway returned no card")
        await _insert_simulated_saved(ctx, card_id, order_id, order.card)
        return SaveStart(card_id=card_id, state=SAVED)

    order_id = new_save_order_id()
    await _insert_pending(ctx, card_id, order_id)
    try:
        order = await gateway.create_save_order(order_id)
    except FlittError as exc:
        ctx.health.record_flitt_error(exc, ctx.clock())
        reason = _reason_of(exc)
        await fail(ctx, card_id, reason, actor=audit.ACTOR_USER)
        return SaveStart(card_id=card_id, state=FAILED, failure_reason=reason)
    return SaveStart(card_id=card_id, state=PENDING, checkout_url=order.checkout_url)


async def settle_save_order(ctx: AppContext, order_id: str) -> str | None:
    """Read the status of our pending save order and act on that signed answer only.

    Returns None when the order is not one of our pending cards (no status read), else
    the card's state after the read: `saved`, `failed` or still `pending` (Flitt not
    final yet, an answer that does not match, or a Flitt error).
    """
    card_id = await pending_card_for_order(ctx, order_id)
    if card_id is None:
        return None
    try:
        result = await gateways(ctx).card.status(order_id, expected_amount=SAVE_AMOUNT)
    except FlittError as exc:
        ctx.health.record_flitt_error(exc, ctx.clock())
        _log.warning("card_status_read_failed", card_id=card_id, error=type(exc).__name__)
        return PENDING
    if result.outcome is ChargeOutcome.APPROVED:
        if result.card is None:
            done = await fail(ctx, card_id, NO_CARD_RETURNED, actor=audit.ACTOR_FLITT)
            return FAILED if done else None
        return SAVED if await save_from_status(ctx, card_id, result.card) else None
    if result.outcome is ChargeOutcome.DECLINED:
        reason = ORDER_EXPIRED if result.order_status == "expired" else DECLINED
        return FAILED if await fail(ctx, card_id, reason, actor=audit.ACTOR_FLITT) else None
    return PENDING
