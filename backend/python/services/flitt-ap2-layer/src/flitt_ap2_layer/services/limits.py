"""Limit proposals and the open mandate pair (part 02, 3.6; part 03, 2.3, 2.4 and 9.7).

The agent proposes limits on the agent door; the signed-in person allows or refuses them on
`/limits/{proposal_id}`. On Yes, one `BEGIN IMMEDIATE` transaction runs the gated
`UPDATE proposals … WHERE state='proposed' AND expires_at>:now RETURNING`, checks that a
card is saved (D2 row 22), signs the open checkout and open payment mandates with the
consent key (`mandates.issue_open_pair`), inserts the `mandate_sets` row and appends the
audit entry. A second Yes matches no row and changes nothing.

Proposal states: `proposed`, `confirmed`, `refused`, `expired`. A `proposed` row past its
`expires_at` is shown and answered as `expired`; the reconciler (T21) stores that state.

For the payment-request checks (T15a), `mandate_set_by_open_payment_jwt_digest` loads a
set by the hash of the open payment mandate's issuer JWT (check 3), and
`saved_instrument` gives the card the agent must name in `payment_instrument`.
"""

import json
import uuid
from collections.abc import Mapping, Sequence
from dataclasses import dataclass
from typing import Any, Final, Literal, Self

from pydantic import BaseModel, ConfigDict, ValidationError
from sqlalchemy import select, update
from sqlalchemy.ext.asyncio import AsyncConnection

from ap2_mandates import keys, mandates
from ap2_mandates.constraints import (
    AcceptableItem,
    AllowedMerchants,
    AllowedPayees,
    AmountRange,
    Budget,
    CheckoutConstraint,
    LineItemRequirement,
    LineItems,
    Merchant,
    Payee,
    PaymentConstraint,
)
from flitt_ap2_layer.api import error_codes as ec
from flitt_ap2_layer.api import rfc3339
from flitt_ap2_layer.api.errors import ApiError
from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db import audit, idempotency
from flitt_ap2_layer.db.schema import cards, mandate_sets, proposals
from flitt_ap2_layer.registry import Registry, shop_registry
from flitt_ap2_layer.web.filters import agent_text

PROPOSED: Final = "proposed"
CONFIRMED: Final = "confirmed"
REFUSED: Final = "refused"
EXPIRED: Final = "expired"
ACTIVE: Final = "active"

GENERAL: Final = "general"
BUY_ORDER: Final = "buy_order"
CURRENCY: Final = "GEL"
AMOUNT_MIN_VALUE: Final = 1
AMOUNT_MAX_VALUE: Final = 10**12
VALID_DAYS_DEFAULT: Final = 7
NOTE_MAX: Final = 200
TITLE_MAX: Final = 80
# Private members of any JWK type (RFC 7518, 6.2.2, 6.3.2 and 6.4.1).
PRIVATE_JWK_MEMBERS: Final = frozenset({"d", "p", "q", "dp", "dq", "qi", "oth", "k"})

ACTION_PROPOSED: Final = "limits_proposed"
ACTION_CONFIRMED: Final = "limits_confirmed"
ACTION_REFUSED: Final = "limits_refused"

type Decision = Literal[
    "confirmed",
    "refused",
    "already_confirmed",
    "already_refused",
    "expired",
    "no_card",
    "not_found",
]


# Body of POST /agent/v1/limits/proposals (shape only; the limits are checked by hand so
# that a bad amount is `limits_invalid` with the field as rule, D3 rows 1 and 6).


class _Shape(BaseModel):
    model_config = ConfigDict(extra="ignore")


class AcceptableItemBody(_Shape):
    id: str
    title: str


class LineItemBody(_Shape):
    id: str
    acceptable_items: list[AcceptableItemBody]
    quantity: int


class ProposalBody(_Shape):
    """The documented body; amounts and `valid_days` are checked by `parse_proposal`."""

    agent_jwk: dict[str, Any]
    kind: Literal["general", "buy_order"]
    currency: str
    amount_min: Any = None
    amount_max: Any
    budget_max: Any = None
    shop_ids: list[str]
    line_items: list[LineItemBody] | None = None
    valid_days: Any = None
    note: str | None = None


@dataclass(frozen=True, slots=True)
class LineItem:
    id: str
    quantity: int
    acceptable_items: tuple[tuple[str, str], ...]  # (id, title), title stripped and capped

    def as_dict(self) -> dict[str, Any]:
        return {
            "id": self.id,
            "quantity": self.quantity,
            "acceptable_items": [{"id": i, "title": t} for i, t in self.acceptable_items],
        }


@dataclass(frozen=True, slots=True)
class Limits:
    """What a proposal asks for, as stored in `proposals.limits`."""

    currency: str
    amount_min: int | None
    amount_max: int
    budget_max: int | None
    shop_ids: tuple[str, ...]
    line_items: tuple[LineItem, ...]
    valid_days: int

    def as_dict(self) -> dict[str, Any]:
        return {
            "currency": self.currency,
            "amount_min": self.amount_min,
            "amount_max": self.amount_max,
            "budget_max": self.budget_max,
            "shop_ids": list(self.shop_ids),
            "line_items": [item.as_dict() for item in self.line_items],
            "valid_days": self.valid_days,
        }

    @classmethod
    def from_dict(cls, data: Mapping[str, Any]) -> Self:
        return cls(
            currency=data["currency"],
            amount_min=data["amount_min"],
            amount_max=data["amount_max"],
            budget_max=data["budget_max"],
            shop_ids=tuple(data["shop_ids"]),
            line_items=tuple(
                LineItem(
                    id=item["id"],
                    quantity=item["quantity"],
                    acceptable_items=tuple(
                        (entry["id"], entry["title"]) for entry in item["acceptable_items"]
                    ),
                )
                for item in data["line_items"]
            ),
            valid_days=data["valid_days"],
        )


@dataclass(frozen=True, slots=True)
class ProposalInput:
    """A proposal body that passed every check."""

    agent_jwk: dict[str, str]
    kind: str
    limits: Limits
    note: str | None


@dataclass(frozen=True, slots=True)
class Proposal:
    id: str
    agent_kid: str
    agent_jwk: dict[str, str]
    kind: str
    limits: Limits
    note: str | None
    state: str
    mandate_set_id: str | None
    created_at: int
    expires_at: int
    decided_at: int | None

    def state_at(self, now: int) -> str:
        """The state to show: a `proposed` row past `expires_at` is `expired`."""
        if self.state == PROPOSED and self.expires_at <= now:
            return EXPIRED
        return self.state


@dataclass(frozen=True, slots=True)
class MandateSet:
    """A `mandate_sets` row."""

    id: str
    proposal_id: str
    kind: str
    agent_kid: str
    agent_jwk: dict[str, str]
    open_checkout: str
    open_checkout_digest: str
    open_payment: str
    open_payment_jwt_digest: str
    currency: str
    budget_max: int | None
    spent: int
    reserved: int
    state: str
    exp: int
    created_at: int


@dataclass(frozen=True, slots=True)
class Instrument:
    """The saved card as the agent names it in `payment_instrument`."""

    id: str
    type: str
    description: str

    def as_dict(self) -> dict[str, str]:
        return {"id": self.id, "type": self.type, "description": self.description}


def new_proposal_id() -> str:
    return f"lp_{uuid.uuid4().hex}"


def new_mandate_set_id() -> str:
    return f"ms_{uuid.uuid4().hex}"


def confirm_url(ctx: AppContext, proposal_id: str) -> str:
    return f"{ctx.settings.public_base_url.rstrip('/')}/limits/{proposal_id}"


# Checking a proposal body.


def _invalid(rule: str, message: str) -> ApiError:
    return ApiError(400, ec.LIMITS_INVALID, rule=rule, message=message)


def _field_path(loc: Sequence[int | str]) -> str:
    return ".".join(str(part) for part in loc) or "body"


def _amount(value: object, rule: str) -> int:
    if type(value) is not int or not AMOUNT_MIN_VALUE <= value <= AMOUNT_MAX_VALUE:
        raise _invalid(rule, f"{rule} must be an integer from 1 to 10^12 (minor units)")
    return value


def _optional_amount(value: object, rule: str) -> int | None:
    return None if value is None else _amount(value, rule)


def public_agent_jwk(jwk: Mapping[str, object]) -> dict[str, str]:
    """The agent's key rebuilt from `kty`, `crv`, `x`, `y` only [R8b]. Raises
    `limits_invalid` rule `agent_jwk` for a private member or a key that is not P-256."""
    if PRIVATE_JWK_MEMBERS & set(jwk):
        raise _invalid("agent_jwk", "agent_jwk must be a public key; a private member was sent")
    if jwk.get("kty") != "EC" or jwk.get("crv") != "P-256":
        raise _invalid("agent_jwk", "agent_jwk must be an EC P-256 public key")
    try:
        public = keys.public_jwk(jwk)
        keys.to_key(public)
    except Exception:  # noqa: BLE001 - any failure means the key is not usable
        raise _invalid("agent_jwk", "agent_jwk is not a valid P-256 public key") from None
    return public


def parse_proposal(body: bytes, registry: Registry) -> ProposalInput:
    """Check a proposal body. Raises `ApiError`: 422 `request_invalid` (rule = the field
    path) for a body of the wrong shape, 400 `limits_invalid` (rule = the field) for a
    limit out of range (D3 rows 1, 6, 12 to 14; CONTRACTS.md 3.2)."""
    try:
        data = json.loads(body)
    except ValueError:
        raise ApiError(
            422, ec.REQUEST_INVALID, rule="body", message="the body is not JSON"
        ) from None
    try:
        shape = ProposalBody.model_validate(data)
    except ValidationError as exc:
        first = exc.errors()[0]
        raise ApiError(
            422, ec.REQUEST_INVALID, rule=_field_path(first["loc"]), message=first["msg"]
        ) from None

    agent_jwk = public_agent_jwk(shape.agent_jwk)
    if shape.currency != CURRENCY:
        raise _invalid("currency", "currency must be GEL")
    amount_max = _amount(shape.amount_max, "amount_max")
    amount_min = _optional_amount(shape.amount_min, "amount_min")
    if amount_min is not None and amount_min > amount_max:
        raise _invalid("amount_min", "amount_min must not be greater than amount_max")
    budget_max = _optional_amount(shape.budget_max, "budget_max")

    shop_ids = tuple(dict.fromkeys(shape.shop_ids))
    if not shop_ids:
        raise _invalid("shop_ids", "shop_ids must name at least one shop")
    unknown = [shop_id for shop_id in shop_ids if registry.by_id(shop_id) is None]
    if unknown:
        raise _invalid("shop_ids", "shop_ids names a shop the layer does not know")

    line_items: tuple[LineItem, ...] = ()
    if shape.line_items is not None:
        if shape.kind != BUY_ORDER:
            raise _invalid("line_items", "line_items are allowed only on a buy_order proposal")
        line_items = tuple(_line_item(item) for item in shape.line_items)

    valid_days = VALID_DAYS_DEFAULT if shape.valid_days is None else shape.valid_days
    if (
        type(valid_days) is not int
        or not mandates.VALID_DAYS_MIN <= valid_days <= mandates.VALID_DAYS_MAX
    ):
        raise _invalid("valid_days", "valid_days must be an integer from 1 to 30")

    note = agent_text(shape.note) or None
    if note is not None and len(note) > NOTE_MAX:
        raise _invalid("note", f"note must be at most {NOTE_MAX} characters")

    limits = Limits(
        currency=CURRENCY,
        amount_min=amount_min,
        amount_max=amount_max,
        budget_max=budget_max,
        shop_ids=shop_ids,
        line_items=line_items,
        valid_days=valid_days,
    )
    return ProposalInput(agent_jwk=agent_jwk, kind=shape.kind, limits=limits, note=note)


def _line_item(item: LineItemBody) -> LineItem:
    if item.quantity < 1 or not item.acceptable_items or not item.id:
        raise _invalid(
            "line_items", "each line item needs an id, a quantity of 1 or more and items"
        )
    entries = tuple(
        (entry.id, agent_text(entry.title, TITLE_MAX)) for entry in item.acceptable_items
    )
    if any(not entry_id for entry_id, _ in entries):
        raise _invalid("line_items", "each acceptable item needs an id")
    return LineItem(id=item.id, quantity=item.quantity, acceptable_items=entries)


# Creating and reading proposals (agent door).


async def stored_answer(
    ctx: AppContext, agent_kid: str, key: str, digest: str
) -> idempotency.StoredAnswer | None:
    """The stored answer for this agent's `Idempotency-Key`, read without the write lock.
    Raises 422 `idempotency_key_reused` when the key came with another body."""
    async with ctx.engines.read.connect() as conn:
        return await idempotency.lookup(
            conn, idempotency.scope_for("proposals", agent_kid), key, digest
        )


async def create_proposal(
    ctx: AppContext, proposal: ProposalInput, *, agent_kid: str, key: str, digest: str
) -> idempotency.StoredAnswer:
    """Insert the proposal, its audit entry and the stored answer in one transaction, and
    return the 201 answer (or the stored one when the same key won meanwhile)."""
    scope = idempotency.scope_for("proposals", agent_kid)
    now = ctx.clock()
    proposal_id = new_proposal_id()
    expires_at = now + ctx.settings.proposal_ttl_seconds
    body = {
        "proposal_id": proposal_id,
        "status": PROPOSED,
        "confirm_url": confirm_url(ctx, proposal_id),
        "expires_at": rfc3339(expires_at),
        "issuer": ctx.settings.ap2_issuer,
    }
    async with ctx.engines.write.begin() as conn:
        stored = await idempotency.lookup(conn, scope, key, digest)
        if stored is not None:
            return stored
        await conn.execute(
            proposals.insert().values(
                id=proposal_id,
                agent_kid=agent_kid,
                agent_jwk=json.dumps(proposal.agent_jwk),
                kind=proposal.kind,
                limits=json.dumps(proposal.limits.as_dict()),
                note=proposal.note,
                state=PROPOSED,
                created_at=now,
                expires_at=expires_at,
            )
        )
        await audit.append(
            conn,
            at=now,
            actor=audit.agent_actor(agent_kid),
            action=ACTION_PROPOSED,
            subject=proposal_id,
            decision=PROPOSED,
            detail={
                "kind": proposal.kind,
                "shop_ids": list(proposal.limits.shop_ids),
                "amount_max": proposal.limits.amount_max,
                "budget_max": proposal.limits.budget_max,
                "valid_days": proposal.limits.valid_days,
            },
        )
        await idempotency.store(conn, scope, key, digest, 201, body, now=now)
    return idempotency.StoredAnswer(201, body)


def _proposal(row: Any) -> Proposal:
    return Proposal(
        id=row.id,
        agent_kid=row.agent_kid,
        agent_jwk=json.loads(row.agent_jwk),
        kind=row.kind,
        limits=Limits.from_dict(json.loads(row.limits)),
        note=row.note,
        state=row.state,
        mandate_set_id=row.mandate_set_id,
        created_at=row.created_at,
        expires_at=row.expires_at,
        decided_at=row.decided_at,
    )


def _mandate_set(row: Any) -> MandateSet:
    return MandateSet(
        id=row.id,
        proposal_id=row.proposal_id,
        kind=row.kind,
        agent_kid=row.agent_kid,
        agent_jwk=json.loads(row.agent_jwk),
        open_checkout=row.open_checkout,
        open_checkout_digest=row.open_checkout_digest,
        open_payment=row.open_payment,
        open_payment_jwt_digest=row.open_payment_jwt_digest,
        currency=row.currency,
        budget_max=row.budget_max,
        spent=row.spent,
        reserved=row.reserved,
        state=row.state,
        exp=row.exp,
        created_at=row.created_at,
    )


async def get_proposal(conn: AsyncConnection, proposal_id: str) -> Proposal | None:
    row = (await conn.execute(select(proposals).where(proposals.c.id == proposal_id))).first()
    return None if row is None else _proposal(row)


async def get_mandate_set(conn: AsyncConnection, mandate_set_id: str) -> MandateSet | None:
    row = (
        await conn.execute(select(mandate_sets).where(mandate_sets.c.id == mandate_set_id))
    ).first()
    return None if row is None else _mandate_set(row)


async def mandate_set_by_open_payment_jwt_digest(
    conn: AsyncConnection, digest: str
) -> MandateSet | None:
    """The set whose open payment mandate has this issuer-JWT hash (check 3, N15a);
    `verify.VerifiedRoot.root_jwt_digest` gives the digest of a presented chain."""
    row = (
        await conn.execute(
            select(mandate_sets).where(mandate_sets.c.open_payment_jwt_digest == digest)
        )
    ).first()
    return None if row is None else _mandate_set(row)


async def saved_instrument(conn: AsyncConnection) -> Instrument | None:
    """The saved card as a payment instrument, or None when no card is saved."""
    row = (
        await conn.execute(
            select(cards.c.id, cards.c.masked_card, cards.c.card_type, cards.c.simulated).where(
                cards.c.state == "saved"
            )
        )
    ).first()
    if row is None:
        return None
    description = " ".join(part for part in (row.card_type, row.masked_card) if part) or "Card"
    if row.simulated:
        description = f"Simulated card {row.masked_card or ''}".rstrip()
    return Instrument(id=row.id, type="card", description=description)


async def known_agent_jwk(ctx: AppContext, agent_kid: str) -> dict[str, str] | None:
    """The public key stored with this agent's mandate sets or proposals, or None when
    the layer has never seen the key (check 0b, `key_not_found`)."""
    async with ctx.engines.read.connect() as conn:
        for table in (mandate_sets, proposals):
            row = (
                await conn.execute(
                    select(table.c.agent_jwk).where(table.c.agent_kid == agent_kid).limit(1)
                )
            ).first()
            if row is not None:
                jwk: dict[str, str] = json.loads(row.agent_jwk)
                return jwk
    return None


async def proposal_for_agent(ctx: AppContext, proposal_id: str, agent_kid: str) -> dict[str, Any]:
    """The answer of `GET /agent/v1/limits/proposals/{id}`; 404 unless the proposal is
    this agent key's [R8a]."""
    now = ctx.clock()
    async with ctx.engines.read.connect() as conn:
        proposal = await get_proposal(conn, proposal_id)
        if proposal is None or proposal.agent_kid != agent_kid:
            raise ApiError(404, ec.NOT_FOUND, message="no such proposal for this agent key")
        mandate_set = None
        instrument = None
        if proposal.state == CONFIRMED and proposal.mandate_set_id is not None:
            mandate_set = await get_mandate_set(conn, proposal.mandate_set_id)
            instrument = await saved_instrument(conn)
    answer: dict[str, Any] = {"status": proposal.state_at(now)}
    if mandate_set is not None:
        answer["mandate_set_id"] = mandate_set.id
        answer["mandates"] = {
            "checkout": mandate_set.open_checkout,
            "payment": mandate_set.open_payment,
        }
        answer["instrument"] = None if instrument is None else instrument.as_dict()
    answer["issuer"] = ctx.settings.ap2_issuer
    return answer


# The person's decision (user door).


def open_constraints(
    kind: str, limits: Limits, registry: Registry
) -> tuple[list[CheckoutConstraint], list[PaymentConstraint]]:
    """The constraints of the open pair, from the proposal (part 04, 2.7). Every merchant
    and payee carries its registry id (the T08 note); `payment.reference` is added by
    `issue_open_pair`."""
    shops = [registry.by_id(shop_id) for shop_id in limits.shop_ids]
    known = [shop for shop in shops if shop is not None]
    if len(known) != len(shops):
        raise ValueError("a proposal names a shop that left the registry")
    checkout: list[CheckoutConstraint] = [
        AllowedMerchants(
            allowed=[Merchant(id=shop.id, name=shop.name, website=shop.website) for shop in known]
        )
    ]
    if kind == BUY_ORDER and limits.line_items:
        checkout.append(
            LineItems(
                items=[
                    LineItemRequirement(
                        id=item.id,
                        quantity=item.quantity,
                        acceptable_items=[
                            AcceptableItem(id=entry_id, title=title)
                            for entry_id, title in item.acceptable_items
                        ],
                    )
                    for item in limits.line_items
                ]
            )
        )
    payment: list[PaymentConstraint] = [
        AmountRange(currency=limits.currency, max=limits.amount_max, min=limits.amount_min)
    ]
    if limits.budget_max is not None:
        payment.append(Budget(max=limits.budget_max, currency=limits.currency))
    payment.append(
        AllowedPayees(
            allowed=[Payee(id=shop.id, name=shop.name, website=shop.website) for shop in known]
        )
    )
    return checkout, payment


class _Rollback(Exception):
    def __init__(self, decision: Decision) -> None:
        super().__init__(decision)
        self.decision = decision


async def _lost_gate(conn: AsyncConnection, proposal_id: str, now: int) -> Decision:
    proposal = await get_proposal(conn, proposal_id)
    if proposal is None:
        return "not_found"
    state = proposal.state_at(now)
    if state == CONFIRMED:
        return "already_confirmed"
    if state == REFUSED:
        return "already_refused"
    return "expired"


async def confirm(ctx: AppContext, proposal_id: str) -> Decision:
    """The person's Yes: `confirmed`, or why nothing changed (`already_confirmed`,
    `already_refused`, `expired`, `no_card`, `not_found`)."""
    now = ctx.clock()
    registry = shop_registry(ctx)
    try:
        async with ctx.engines.write.begin() as conn:
            row = (
                await conn.execute(
                    update(proposals)
                    .where(
                        proposals.c.id == proposal_id,
                        proposals.c.state == PROPOSED,
                        proposals.c.expires_at > now,
                    )
                    .values(state=CONFIRMED, decided_at=now)
                    .returning(proposals)
                )
            ).first()
            if row is None:
                raise _Rollback(await _lost_gate(conn, proposal_id, now))
            if await saved_instrument(conn) is None:
                raise _Rollback("no_card")
            proposal = _proposal(row)
            checkout, payment = open_constraints(proposal.kind, proposal.limits, registry)
            pair = mandates.issue_open_pair(
                checkout_constraints=checkout,
                payment_constraints=payment,
                agent_jwk=proposal.agent_jwk,
                consent_key=ctx.keys.consent,
                now=now,
                valid_days=proposal.limits.valid_days,
            )
            mandate_set_id = new_mandate_set_id()
            await conn.execute(
                mandate_sets.insert().values(
                    id=mandate_set_id,
                    proposal_id=proposal.id,
                    kind=proposal.kind,
                    agent_kid=proposal.agent_kid,
                    agent_jwk=json.dumps(proposal.agent_jwk),
                    open_checkout=pair.open_checkout,
                    open_checkout_digest=pair.open_checkout_digest,
                    open_payment=pair.open_payment,
                    open_payment_jwt_digest=pair.open_payment_jwt_digest,
                    currency=proposal.limits.currency,
                    budget_max=proposal.limits.budget_max,
                    spent=0,
                    reserved=0,
                    state=ACTIVE,
                    exp=pair.exp,
                    created_at=now,
                )
            )
            await conn.execute(
                update(proposals)
                .where(proposals.c.id == proposal.id)
                .values(mandate_set_id=mandate_set_id)
            )
            await audit.append(
                conn,
                at=now,
                actor=audit.ACTOR_USER,
                action=ACTION_CONFIRMED,
                subject=proposal.id,
                decision=CONFIRMED,
                detail={
                    "mandate_set_id": mandate_set_id,
                    "agent_kid": proposal.agent_kid,
                    "exp": pair.exp,
                },
            )
    except _Rollback as lost:
        return lost.decision
    return "confirmed"


async def refuse(ctx: AppContext, proposal_id: str) -> Decision:
    """The person's No: `refused`, or why nothing changed."""
    now = ctx.clock()
    try:
        async with ctx.engines.write.begin() as conn:
            row = (
                await conn.execute(
                    update(proposals)
                    .where(
                        proposals.c.id == proposal_id,
                        proposals.c.state == PROPOSED,
                        proposals.c.expires_at > now,
                    )
                    .values(state=REFUSED, decided_at=now)
                    .returning(proposals.c.id, proposals.c.agent_kid)
                )
            ).first()
            if row is None:
                raise _Rollback(await _lost_gate(conn, proposal_id, now))
            await audit.append(
                conn,
                at=now,
                actor=audit.ACTOR_USER,
                action=ACTION_REFUSED,
                subject=row.id,
                decision=REFUSED,
                detail={"agent_kid": row.agent_kid},
            )
    except _Rollback as lost:
        return lost.decision
    return "refused"


@dataclass(frozen=True, slots=True)
class PageView:
    """What `/limits/{id}` shows."""

    proposal: Proposal
    state: str
    shop_names: tuple[str, ...]
    until: int
    card_saved: bool


async def page_view(ctx: AppContext, proposal_id: str) -> PageView | None:
    """Read the page's data (read engine); None for an unknown id."""
    now = ctx.clock()
    registry = shop_registry(ctx)
    async with ctx.engines.read.connect() as conn:
        proposal = await get_proposal(conn, proposal_id)
        if proposal is None:
            return None
        card = await saved_instrument(conn)
        mandate_set = None
        if proposal.mandate_set_id is not None:
            mandate_set = await get_mandate_set(conn, proposal.mandate_set_id)
    names = []
    for shop_id in proposal.limits.shop_ids:
        shop = registry.by_id(shop_id)
        names.append(shop.name if shop is not None else shop_id)
    until = (
        mandate_set.exp
        if mandate_set is not None
        else now + proposal.limits.valid_days * mandates.DAY_SECONDS
    )
    return PageView(
        proposal=proposal,
        state=proposal.state_at(now),
        shop_names=tuple(names),
        until=until,
        card_saved=card is not None,
    )
