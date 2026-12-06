"""Exception approval: the person's Yes or No on a `pending_approval` payment request
[part 02 9.1; part 03 9.7; R1, R6, R8i].

Yes (`approve`), in one write transaction on the write engine:
1. the token-expiry sweep, then the approval-expiry sweep [N16f, D2 rows 2, 14 and 15];
2. the gated decide statement `pending_approval -> approved` with
   `approval_expires_at > now` [R8i];
3. the re-checks: a card is saved, the mandate set is `active` and its `exp` has not
   passed. A failure rolls the whole transaction back, so the request stays
   `pending_approval` and the page says why (D2 row 43);
4. the approval mandate, signed with the consent key (`mandates.issue_approval`) over the
   request's transaction id, payee (registry shop), amount and the card saved now, stored
   in `approval_mandate` exactly as signed (the shop door takes the receipt `reference`
   from it, T16);
5. the reserve without the budget condition, once [R1];
6. the token, as the allow path issues it (`payment_requests.issue_token`), bound to the
   saved card [R6];
7. one audit entry.

No (`refuse`): the sweeps, the gated statement `pending_approval -> refused` (`live=0`,
reason `refused_by_user` in `message`), one audit entry. Nothing is released: nothing was
held [R1].

A second press of either button finds no `pending_approval` row and changes nothing.
"""

import json
from dataclasses import dataclass
from typing import Any, Final, Literal

from sqlalchemy import select, update
from sqlalchemy.ext.asyncio import AsyncConnection

from ap2_mandates import mandates
from ap2_mandates.constraints import Payee, PaymentAmount, PaymentInstrument
from flitt_ap2_layer.api.user.home import Checkout, read_checkout
from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db import audit
from flitt_ap2_layer.db.schema import mandate_sets, payment_requests, payment_tokens, payments
from flitt_ap2_layer.registry import shop_registry
from flitt_ap2_layer.services import limits
from flitt_ap2_layer.services import payment_requests as requests
from flitt_ap2_layer.web import status as words
from flitt_ap2_layer.web.filters import money

PENDING: Final = requests.PENDING
APPROVED: Final = requests.APPROVED
REFUSED: Final = requests.REFUSED
DENIED: Final = requests.DENIED

# Refusal reasons, stored in `payment_requests.message` (no reason column exists).
REFUSED_BY_USER: Final = "refused_by_user"
APPROVAL_EXPIRED: Final = "approval_expired"

ACTION_APPROVED: Final = "payment_request_approved"
ACTION_REFUSED: Final = "payment_request_refused"
ACTION_APPROVAL_EXPIRED: Final = "approval_expired"

type Decision = Literal[
    "approved",
    "refused",
    "already_approved",
    "already_refused",
    "expired",
    "no_card",
    "set_inactive",
    "set_expired",
    "not_found",
]

FINAL_PAYMENT_STATES: Final = frozenset({"charged", "declined", "refunded"})
FINAL_TOKEN_STATES: Final = frozenset({"expired", "released"})


class _Rollback(Exception):
    def __init__(self, decision: Decision) -> None:
        super().__init__(decision)
        self.decision = decision


# Approval expiry (D2 row 15).


async def expire_approvals(conn: AsyncConnection, now: int) -> int:
    """Move every `pending_approval` request past `approval_expires_at` to `refused`
    (`live=0`, reason `approval_expired` in `message`), in the caller's write transaction,
    with one audit entry each (actor `system`). Nothing is released: nothing was held
    [R1]. Returns how many moved. The reconciler (T21) may call this too."""
    expired = (
        await conn.execute(
            update(payment_requests)
            .where(payment_requests.c.state == PENDING)
            .where(payment_requests.c.approval_expires_at <= now)
            .values(state=REFUSED, decided_at=now, live=0, message=APPROVAL_EXPIRED)
            .returning(payment_requests.c.id)
        )
    ).all()
    for row in expired:
        await audit.append(
            conn,
            at=now,
            actor=audit.ACTOR_SYSTEM,
            action=ACTION_APPROVAL_EXPIRED,
            subject=row.id,
            decision=REFUSED,
            detail={"reason": APPROVAL_EXPIRED},
        )
    return len(expired)


async def _sweep(conn: AsyncConnection, now: int) -> None:
    await requests.expire_tokens(conn, now)
    await expire_approvals(conn, now)


def _gate(payment_request_id: str, now: int) -> Any:
    """The decide statement [R8i]; the caller adds `.values(...)`."""
    return (
        update(payment_requests)
        .where(payment_requests.c.id == payment_request_id)
        .where(payment_requests.c.state == PENDING)
        .where(payment_requests.c.approval_expires_at > now)
    )


async def _lost_gate(conn: AsyncConnection, payment_request_id: str) -> Decision:
    """Why the gate matched nothing (after the sweeps, an overdue request is `refused`
    with reason `approval_expired`)."""
    row = (
        await conn.execute(
            select(payment_requests.c.state, payment_requests.c.message).where(
                payment_requests.c.id == payment_request_id
            )
        )
    ).first()
    if row is None or row.state == DENIED:
        return "not_found"
    if row.state == APPROVED:
        return "already_approved"
    if row.state == REFUSED and row.message == APPROVAL_EXPIRED:
        return "expired"
    if row.state == REFUSED:
        return "already_refused"
    return "expired"  # still pending: past `approval_expires_at`


async def _recheck(conn: AsyncConnection, mandate_set_id: str, now: int) -> Decision | None:
    """R8i: the mandate set is `active` and not expired. (The card is checked by the
    caller, which needs the instrument.)"""
    found = (
        await conn.execute(
            select(mandate_sets.c.state, mandate_sets.c.exp).where(
                mandate_sets.c.id == mandate_set_id
            )
        )
    ).first()
    if found is None or found.state != "active":
        return "set_inactive"
    if found.exp <= now:
        return "set_expired"
    return None


def _payee(ctx: AppContext, shop_id: str) -> Payee:
    shop = shop_registry(ctx).by_id(shop_id)
    if shop is None:  # row 8 matched the registry when the request was made
        return Payee(id=shop_id, name=shop_id)
    return Payee(id=shop.id, name=shop.name, website=shop.website)


async def approve(ctx: AppContext, payment_request_id: str) -> Decision:
    """The person's Yes. Returns `approved`, or why nothing changed."""
    now = ctx.clock()
    try:
        async with ctx.engines.write.begin() as conn:
            await _sweep(conn, now)
            row = (
                await conn.execute(
                    _gate(payment_request_id, now)
                    .values(state=APPROVED, decided_at=now)
                    .returning(payment_requests)
                )
            ).first()
            if row is None:
                return await _lost_gate(conn, payment_request_id)
            card = await limits.saved_instrument(conn)
            if card is None:
                raise _Rollback("no_card")
            failed = await _recheck(conn, row.mandate_set_id, now)
            if failed is not None:
                raise _Rollback(failed)
            approval = mandates.issue_approval(
                consent_key=ctx.keys.consent,
                transaction_id=row.transaction_id,
                payee=_payee(ctx, row.shop_id),
                payment_amount=PaymentAmount(amount=row.amount, currency=row.currency),
                payment_instrument=PaymentInstrument(
                    id=card.id, type=card.type, description=card.description
                ),
                now=now,
            )
            await conn.execute(
                update(payment_requests)
                .where(payment_requests.c.id == row.id)
                .values(approval_mandate=approval)
            )
            reserved = (
                await conn.execute(
                    update(mandate_sets)
                    .where(mandate_sets.c.id == row.mandate_set_id)
                    .where(mandate_sets.c.state == "active")
                    .values(reserved=mandate_sets.c.reserved + row.amount)
                    .returning(mandate_sets.c.id)
                )
            ).first()
            if reserved is None:  # cannot happen: the set was checked under the lock
                raise RuntimeError("the approval reserve matched no active set")
            await requests.issue_token(
                ctx,
                conn,
                payment_request_id=row.id,
                shop_id=row.shop_id,
                transaction_id=row.transaction_id,
                amount=row.amount,
                currency=row.currency,
                card_id=card.id,
                now=now,
            )
            await audit.append(
                conn,
                at=now,
                actor=audit.ACTOR_USER,
                action=ACTION_APPROVED,
                subject=row.id,
                decision=APPROVED,
                detail={
                    "mandate_set_id": row.mandate_set_id,
                    "shop_id": row.shop_id,
                    "amount": row.amount,
                    "currency": row.currency,
                    "card_id": card.id,
                },
            )
    except _Rollback as lost:
        return lost.decision
    return "approved"


async def refuse(ctx: AppContext, payment_request_id: str) -> Decision:
    """The person's No. Returns `refused`, or why nothing changed."""
    now = ctx.clock()
    async with ctx.engines.write.begin() as conn:
        await _sweep(conn, now)
        row = (
            await conn.execute(
                _gate(payment_request_id, now)
                .values(state=REFUSED, decided_at=now, live=0, message=REFUSED_BY_USER)
                .returning(payment_requests.c.id, payment_requests.c.amount)
            )
        ).first()
        if row is None:
            return await _lost_gate(conn, payment_request_id)
        await audit.append(
            conn,
            at=now,
            actor=audit.ACTOR_USER,
            action=ACTION_REFUSED,
            subject=row.id,
            decision=REFUSED,
            detail={"reason": REFUSED_BY_USER, "amount": row.amount},
        )
    return "refused"


# The page's data.

type PageState = Literal["pending", "approved", "refused", "withdrawn", "expired"]


@dataclass(frozen=True, slots=True)
class Sentence:
    """One page sentence in both languages, built from the same numbers [P10]: the page
    prints `ka` first, then `en`. `key` is the broken rule (`payment.budget`, ...) or the
    blocker code (`no_card`, ...)."""

    key: str
    en: str
    ka: str


BLOCKERS: Final[dict[str, Sentence]] = {
    "no_card": Sentence(
        "no_card",
        "No card is saved. Save a card, then approve.",
        "ბარათი შენახული არ არის. შეინახეთ ბარათი და შემდეგ დაადასტურეთ.",
    ),
    "set_inactive": Sentence(
        "set_inactive",
        "Your limits for this agent are no longer active.",
        "ამ აგენტის ლიმიტები აღარ მოქმედებს.",
    ),
    "set_expired": Sentence(
        "set_expired",
        "Your limits for this agent have expired.",
        "ამ აგენტის ლიმიტებს ვადა გაუვიდა.",
    ),
}

GENERIC_KA: Final = "ეს შენაძენი თქვენს ლიმიტს არღვევს."


@dataclass(frozen=True, slots=True)
class Budget:
    budget_max: int | None
    spent: int
    reserved: int

    @property
    def left(self) -> int | None:
        if self.budget_max is None:
            return None
        return max(self.budget_max - self.spent - self.reserved, 0)


@dataclass(frozen=True, slots=True)
class PageView:
    """What `/approvals/{id}` shows."""

    id: str
    state: PageState
    status: words.Status
    shop: str
    checkout: Checkout
    currency: str
    amount: int
    broken: tuple[Sentence, ...]
    budget: Budget | None
    agent_kid: str
    approval_expires_at: int
    decided_at: int | None
    blockers: tuple[Sentence, ...]
    token_expires_at: int | None
    final: bool


def limit_sentence(entry: Any, currency: str) -> Sentence:
    """One broken limit as a plain sentence in English and Georgian, with the limit and the
    requested value. In Georgian the amounts sit in brackets, so no case ending is joined
    to a number. An unknown rule gets a generic sentence in both languages."""
    if not isinstance(entry, dict):
        return Sentence("", "A limit was broken.", GENERIC_KA)
    rule = entry.get("rule")
    key = rule if isinstance(rule, str) else ""
    limit = entry.get("limit")
    requested = entry.get("requested")
    if isinstance(limit, str) or isinstance(requested, str):
        return Sentence(
            key,
            f"This purchase is in {requested}, but your limits are in {limit}.",
            f"შენაძენის ვალუტაა {requested}, თქვენი ლიმიტების ვალუტა კი {limit}.",
        )
    if not isinstance(limit, int) or not isinstance(requested, int):
        return Sentence(key, f"A limit was broken ({rule}).", GENERIC_KA)
    if rule == "payment.budget":
        remaining = entry.get("remaining")
        left = remaining if isinstance(remaining, int) else 0
        over = money(requested - remaining if isinstance(remaining, int) else requested, currency)
        budget, asked, rest = (
            money(limit, currency),
            money(requested, currency),
            money(left, currency),
        )
        return Sentence(
            key,
            f"This takes you {over} over your budget of {budget}: the purchase is {asked} "
            f"and {rest} was left.",
            f"შენაძენის თანხა ({asked}) აღემატება ბიუჯეტის ნაშთს ({rest}). "
            f"ჯამური ბიუჯეტი: {budget}, გადაჭარბება: {over}.",
        )
    if rule == "payment.amount_range":
        asked, bound = money(requested, currency), money(limit, currency)
        if requested > limit:
            return Sentence(
                key,
                f"This purchase is {asked}, over your limit of {bound} per purchase.",
                f"შენაძენის თანხა ({asked}) აღემატება ერთი შენაძენის მაქსიმალურ თანხას ({bound}).",
            )
        return Sentence(
            key,
            f"This purchase is {asked}, under your minimum of {bound} per purchase.",
            f"შენაძენის თანხა ({asked}) ნაკლებია ერთი შენაძენის მინიმალურ თანხაზე ({bound}).",
        )
    if rule == "payment.agent_recurrence":
        return Sentence(
            key,
            f"This would be purchase number {requested} in this period; your limit is {limit}.",
            f"ეს იქნებოდა ამ პერიოდის შენაძენი ნომერი {requested}. თქვენი ლიმიტია {limit}.",
        )
    return Sentence(
        key,
        f"A limit was broken ({rule}): the limit is {limit}, this purchase asks for {requested}.",
        GENERIC_KA,
    )


def _state_of(row: Any, now: int) -> PageState:
    if row.state == PENDING:
        return "pending" if row.approval_expires_at > now else "expired"
    if row.state == APPROVED:
        return "approved"
    if row.message == APPROVAL_EXPIRED:
        return "expired"
    if row.message == requests.RELEASED_BY_AGENT:
        return "withdrawn"
    return "refused"


async def page_view(ctx: AppContext, payment_request_id: str) -> PageView | None:
    """Read the page's data on the read engine; None for an unknown or denied request
    (a denied request has no page)."""
    now = ctx.clock()
    async with ctx.engines.read.connect() as conn:
        row = (
            await conn.execute(
                select(payment_requests).where(payment_requests.c.id == payment_request_id)
            )
        ).first()
        if row is None or row.state not in (PENDING, APPROVED, REFUSED):
            return None
        if row.approval_expires_at is None:  # refused by release before any approval
            return None
        ms = (
            await conn.execute(
                select(
                    mandate_sets.c.budget_max,
                    mandate_sets.c.spent,
                    mandate_sets.c.reserved,
                    mandate_sets.c.state,
                    mandate_sets.c.exp,
                ).where(mandate_sets.c.id == row.mandate_set_id)
            )
        ).first()
        token = (
            await conn.execute(
                select(
                    payment_tokens.c.id, payment_tokens.c.state, payment_tokens.c.expires_at
                ).where(payment_tokens.c.payment_request_id == row.id)
            )
        ).first()
        payment = (
            None
            if token is None
            else (
                await conn.execute(
                    select(payments.c.state, payments.c.refunded).where(
                        payments.c.token_id == token.id
                    )
                )
            ).first()
        )
        card = await limits.saved_instrument(conn)
    state = _state_of(row, now)
    blockers: list[Sentence] = []
    if state == "pending":
        if card is None:
            blockers.append(BLOCKERS["no_card"])
        if ms is None or ms.state != "active":
            blockers.append(BLOCKERS["set_inactive"])
        elif ms.exp <= now:
            blockers.append(BLOCKERS["set_expired"])
    token_state = None if token is None else str(token.state)
    if token is not None and token.state == requests.ISSUED and token.expires_at <= now:
        token_state = requests.EXPIRED
    payment_state = None if payment is None else str(payment.state)
    if state == "expired":
        shown = words.EXPIRED_UNUSED
    elif state == "pending":
        shown = words.WAITING_APPROVAL
    else:
        shown = words.status_of(
            row.state, token_state, payment_state, 0 if payment is None else payment.refunded
        )
    final = state != "approved" or (
        payment_state in FINAL_PAYMENT_STATES
        or (payment_state is None and token_state in FINAL_TOKEN_STATES)
    )
    shop = shop_registry(ctx).by_id(row.shop_id) if row.shop_id else None
    currency = row.currency or "GEL"
    broken = json.loads(row.broken_limits) if row.broken_limits else []
    return PageView(
        id=row.id,
        state=state,
        status=shown,
        shop=shop.name if shop is not None else "Unknown shop",
        checkout=read_checkout(row.checkout_jwt),
        currency=currency,
        amount=row.amount or 0,
        broken=tuple(limit_sentence(entry, currency) for entry in broken),
        budget=None if ms is None else Budget(ms.budget_max, ms.spent, ms.reserved),
        agent_kid=row.agent_kid,
        approval_expires_at=row.approval_expires_at,
        decided_at=row.decided_at,
        blockers=tuple(blockers),
        token_expires_at=None if token is None else token.expires_at,
        final=final,
    )
