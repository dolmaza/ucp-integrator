"""User door: `/` (home), the signed-in overview of the ledger [N7, N16b, P4, P7].

Read-only, on the read engine. Top to bottom: purchases waiting for approval, limit
proposals waiting for confirmation, each active limit set with its budget, the last 10
purchases, the card line, the decline-switch notice, and links to `/audit` and `/demo`.
The page refreshes every 2 seconds without JavaScript [P4].

Shop names come from the registry only [P2]. Items and total of a purchase come only from
the stored gateway-signed checkout JWT (its payload, decoded), never from text the agent
sent [P6, N16h]. A Blocked row shows no items: a request denied before row 9 holds a
checkout JWT whose signature was never verified.
"""

import json
from dataclasses import dataclass, field
from typing import Any

from fastapi import APIRouter, Request
from sqlalchemy import select
from sqlalchemy.ext.asyncio import AsyncConnection
from starlette.responses import Response

from ap2_mandates import b64
from flitt_ap2_layer.api.auth_user import PageUser, render, to_login
from flitt_ap2_layer.context import AppContext, Ctx
from flitt_ap2_layer.db.schema import (
    cards,
    flags,
    mandate_sets,
    payment_requests,
    payment_tokens,
    payments,
    proposals,
)
from flitt_ap2_layer.registry import shop_registry
from flitt_ap2_layer.web.filters import agent_text
from flitt_ap2_layer.web.status import Status, blocked_reason, status_of

router = APIRouter()

RECENT_LIMIT = 10
ITEM_TITLE_LIMIT = 80
UNKNOWN_SHOP = "Unknown shop"


@dataclass(frozen=True)
class Item:
    title: str
    quantity: int


@dataclass(frozen=True)
class Checkout:
    """What the page shows of a stored checkout JWT."""

    total: int | None
    currency: str | None
    items: tuple[Item, ...]


@dataclass(frozen=True)
class Approval:
    id: str
    shop: str
    checkout: Checkout
    expires_at: int | None


@dataclass(frozen=True)
class Proposal:
    id: str
    agent_kid: str
    created_at: int
    expires_at: int


@dataclass(frozen=True)
class LimitSet:
    id: str
    agent_kid: str
    currency: str
    amount_max: int | None
    budget_max: int | None
    spent: int
    reserved: int
    exp: int
    shops: tuple[str, ...]
    expired: bool

    @property
    def used(self) -> int:
        return self.spent + self.reserved

    @property
    def left(self) -> int | None:
        return None if self.budget_max is None else max(self.budget_max - self.used, 0)

    @property
    def over(self) -> int:
        """How far spent plus reserved passes the budget (an approved exception)."""
        return 0 if self.budget_max is None else max(self.used - self.budget_max, 0)

    def percent(self, amount: int) -> float:
        """A share of the bar, 0 to 100; the bar's whole is the budget, or the used
        amount when that is larger."""
        whole = max(self.budget_max or 0, self.used)
        return 0.0 if whole == 0 else round(100 * amount / whole, 2)


@dataclass(frozen=True)
class Purchase:
    id: str
    created_at: int
    shop: str
    checkout: Checkout
    status: Status
    blocked: bool
    reason: tuple[str, str | None] | None
    refunded: int
    simulated: bool | None  # None: no payment row yet
    flitt_payment_id: str | None
    rrn: str | None
    payment_currency: str | None


@dataclass(frozen=True)
class SavedCard:
    masked_card: str | None
    card_type: str | None
    simulated: bool


@dataclass
class HomeView:
    approvals: list[Approval] = field(default_factory=list)
    proposals: list[Proposal] = field(default_factory=list)
    limit_sets: list[LimitSet] = field(default_factory=list)
    purchases: list[Purchase] = field(default_factory=list)
    card: SavedCard | None = None
    decline_armed: bool = False


def read_checkout(checkout_jwt: str | None) -> Checkout:
    """The total, currency and items of a stored checkout JWT's payload. The signature
    was checked when the request was made (row 9); here only the payload is read. A
    missing or unreadable JWT gives an empty checkout."""
    payload: Any = None
    if checkout_jwt:
        parts = checkout_jwt.split(".")
        if len(parts) == 3:
            try:
                payload = json.loads(b64.decode(parts[1]))
            except ValueError:
                payload = None
    if not isinstance(payload, dict):
        return Checkout(None, None, ())
    currency = payload.get("currency")
    total: int | None = None
    for entry in payload.get("totals") or ():
        if isinstance(entry, dict) and entry.get("type") == "total":
            amount = entry.get("amount")
            if isinstance(amount, int) and not isinstance(amount, bool):
                total = amount
            break
    items: list[Item] = []
    for line in payload.get("line_items") or ():
        if not isinstance(line, dict):
            continue
        item = line.get("item")
        title = item.get("title") if isinstance(item, dict) else None
        quantity = line.get("quantity")
        items.append(
            Item(
                agent_text(title if isinstance(title, str) else "", ITEM_TITLE_LIMIT),
                quantity if isinstance(quantity, int) and not isinstance(quantity, bool) else 0,
            )
        )
    return Checkout(total, currency if isinstance(currency, str) else None, tuple(items))


def _shop_name(ctx: AppContext, shop_id: str | None) -> str:
    shop = shop_registry(ctx).by_id(shop_id) if shop_id else None
    return shop.name if shop is not None else UNKNOWN_SHOP


def _limits_of(text: str | None) -> dict[str, Any]:
    try:
        limits = json.loads(text) if text else {}
    except ValueError:
        return {}
    return limits if isinstance(limits, dict) else {}


async def _approvals(ctx: AppContext, conn: AsyncConnection, now: int) -> list[Approval]:
    rows = await conn.execute(
        select(payment_requests)
        .where(
            payment_requests.c.state == "pending_approval",
            payment_requests.c.approval_expires_at > now,
        )
        .order_by(payment_requests.c.created_at, payment_requests.c.id)
    )
    return [
        Approval(
            row.id,
            _shop_name(ctx, row.shop_id),
            read_checkout(row.checkout_jwt),
            row.approval_expires_at,
        )
        for row in rows
    ]


async def _proposals(conn: AsyncConnection, now: int) -> list[Proposal]:
    rows = await conn.execute(
        select(proposals)
        .where(proposals.c.state == "proposed", proposals.c.expires_at > now)
        .order_by(proposals.c.created_at, proposals.c.id)
    )
    return [Proposal(row.id, row.agent_kid, row.created_at, row.expires_at) for row in rows]


async def _limit_sets(ctx: AppContext, conn: AsyncConnection, now: int) -> list[LimitSet]:
    rows = await conn.execute(
        select(mandate_sets, proposals.c.limits)
        .join(proposals, proposals.c.id == mandate_sets.c.proposal_id, isouter=True)
        .where(mandate_sets.c.state == "active")
        .order_by(mandate_sets.c.created_at, mandate_sets.c.id)
    )
    found: list[LimitSet] = []
    for row in rows:
        limits = _limits_of(row.limits)
        amount_max = limits.get("amount_max")
        shop_ids = limits.get("shop_ids") or []
        found.append(
            LimitSet(
                id=row.id,
                agent_kid=row.agent_kid,
                currency=row.currency,
                amount_max=amount_max if isinstance(amount_max, int) else None,
                budget_max=row.budget_max,
                spent=row.spent,
                reserved=row.reserved,
                exp=row.exp,
                shops=tuple(
                    _shop_name(ctx, shop_id) for shop_id in shop_ids if isinstance(shop_id, str)
                ),
                expired=row.exp <= now,
            )
        )
    return found


async def _purchases(ctx: AppContext, conn: AsyncConnection) -> list[Purchase]:
    rows = await conn.execute(
        select(
            payment_requests,
            payment_tokens.c.state.label("token_state"),
            payments.c.state.label("payment_state"),
            payments.c.refunded,
            payments.c.simulated,
            payments.c.flitt_payment_id,
            payments.c.rrn,
            payments.c.currency.label("payment_currency"),
        )
        .join(
            payment_tokens,
            payment_tokens.c.payment_request_id == payment_requests.c.id,
            isouter=True,
        )
        .join(payments, payments.c.payment_request_id == payment_requests.c.id, isouter=True)
        .order_by(payment_requests.c.created_at.desc(), payment_requests.c.id.desc())
        .limit(RECENT_LIMIT)
    )
    found: list[Purchase] = []
    for row in rows:
        blocked = row.state == "denied"
        checkout = read_checkout(row.checkout_jwt)
        if blocked:
            checkout = Checkout(checkout.total, checkout.currency, ())
        has_payment = row.payment_state is not None
        found.append(
            Purchase(
                id=row.id,
                created_at=row.created_at,
                shop=_shop_name(ctx, row.shop_id),
                checkout=checkout,
                status=status_of(row.state, row.token_state, row.payment_state, row.refunded or 0),
                blocked=blocked,
                reason=blocked_reason(row.deny_code, row.deny_rule) if blocked else None,
                refunded=row.refunded or 0,
                simulated=bool(row.simulated) if has_payment else None,
                flitt_payment_id=row.flitt_payment_id,
                rrn=row.rrn,
                payment_currency=row.payment_currency,
            )
        )
    return found


async def home_view(ctx: AppContext) -> HomeView:
    """Everything the home page shows, read in one read-engine connection."""
    now = ctx.clock()
    async with ctx.engines.read.connect() as conn:
        card = (await conn.execute(select(cards).where(cards.c.state == "saved").limit(1))).first()
        armed = (
            await conn.execute(select(flags.c.value).where(flags.c.name == "decline_next"))
        ).scalar()
        return HomeView(
            approvals=await _approvals(ctx, conn, now),
            proposals=await _proposals(conn, now),
            limit_sets=await _limit_sets(ctx, conn, now),
            purchases=await _purchases(ctx, conn),
            card=None
            if card is None
            else SavedCard(card.masked_card, card.card_type, bool(card.simulated)),
            decline_armed=armed == "1",
        )


@router.get("/")
async def home(request: Request, ctx: Ctx, user: PageUser) -> Response:
    if user is None:
        return to_login(request)
    return render(ctx, request, "home.html", {"view": await home_view(ctx)})
