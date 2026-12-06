"""Payment requests: decide, persist, reserve, issue the token; read; release.

`request_payment` is `POST /agent/v1/payment-requests` after the signature (0a, 0b):
- 0c: the stored answer for (agent key, `Idempotency-Key`) is rebuilt from the
  `payment_requests` row [R4]; the same key with another body is 422
  `idempotency_key_reused`; a body of the wrong shape is 422 `request_invalid`.
- Loads on the read engine (D2 row 35): the mandate set by `open_payment_jwt_digest`, the
  saved card, the registry; then row 9 through `registry.verify_checkout` for the shop
  `checks.shop_for_gateway` names. `GatewayUnreachable` is 503 `gateway_unreachable`
  (D1 row 6), audited (D2 row 37), nothing stored.
- One write transaction (`BEGIN IMMEDIATE`): the token-expiry sweep first [N16f, D2 row
  2]; the same-key and live-checkout lookups, made under the write lock, so they see
  exactly what the two unique indexes `uq_payment_requests_agent_idem` and
  `uq_payment_requests_live_txn` would refuse [R4]; the ledger read; `checks.evaluate`;
  then the insert of the row with its final state (D2 row 16), for an allow the
  conditional reserve (zero rows: `pending_approval` with the budget broken [R1]) and the
  token; one audit entry. A unique-index violation that still happens (it cannot while
  every writer takes `BEGIN IMMEDIATE`) rolls the transaction back and the decision runs
  once more, where the lookups find the winner.
- The answer is built after the commit [R3].

`release` is the one release function of the agent's `release` and the shop's `void`
[R8a].

Token text never goes into a log line, an audit entry or an error: it lives only in
`payment_tokens.token_clear` while `issued` [R8g, N16i].
"""

import hashlib
import json
import secrets
import uuid
from dataclasses import dataclass, field, replace
from typing import Any, Final

from pydantic import BaseModel, ConfigDict, StrictStr, ValidationError
from sqlalchemy import select, update
from sqlalchemy.exc import IntegrityError
from sqlalchemy.ext.asyncio import AsyncConnection

from ap2_mandates import receipts
from ap2_mandates.constraints import PAYMENT_BUDGET, BrokenLimit
from ap2_mandates.errors import Ap2Error
from ap2_mandates.keys import public_jwk
from flitt_ap2_layer import registry
from flitt_ap2_layer.api import error_codes as ec
from flitt_ap2_layer.api import rfc3339
from flitt_ap2_layer.api.errors import ApiError, error_body
from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db import audit
from flitt_ap2_layer.db.schema import mandate_sets, payment_requests, payment_tokens, payments
from flitt_ap2_layer.services import checks, limits

TOKEN_PREFIX: Final = "ap2t_"  # noqa: S105 - a fixed prefix, not a secret
TOKEN_BYTES: Final = 32  # 43 base64url characters

ALLOWED: Final = "allowed"
PENDING: Final = "pending_approval"
APPROVED: Final = "approved"
REFUSED: Final = "refused"
DENIED: Final = "denied"

ISSUED: Final = "issued"
RELEASED: Final = "released"
EXPIRED: Final = "expired"

RELEASED_BY_AGENT: Final = "released_by_agent"
RELEASE_REASONS: Final = ("complete_refused", "abandoned", "price_changed", "out_of_stock")

ACTION_REQUEST: Final = "payment_request"
ACTION_TOKEN_EXPIRED: Final = "token_expired"  # noqa: S105 - an audit action name
ACTION_TOKEN_RELEASED: Final = "token_released"  # noqa: S105 - an audit action name
ACTION_REQUEST_RELEASED: Final = "payment_request_released"

RETRY_AFTER_PENDING: Final = "2"  # Q4


@dataclass(frozen=True, slots=True)
class Answer:
    """A success answer of the agent door (errors are raised as `ApiError`)."""

    status_code: int
    body: dict[str, Any]
    headers: dict[str, str] = field(default_factory=dict)


def new_payment_request_id() -> str:
    return f"pr_{uuid.uuid4().hex}"


def new_token() -> str:
    """`ap2t_` + 32 random bytes in base64url (43 characters) [part 03 section 7]."""
    return TOKEN_PREFIX + secrets.token_urlsafe(TOKEN_BYTES)


def token_id_of(token: str) -> str:
    """`payment_tokens.id`: the SHA-256 hex of the token text [R8g]."""
    return hashlib.sha256(token.encode("utf-8")).hexdigest()


def approval_url(ctx: AppContext, payment_request_id: str) -> str:
    return f"{ctx.settings.public_base_url.rstrip('/')}/approvals/{payment_request_id}"


# Body (row 0c).


class _Body(BaseModel):
    model_config = ConfigDict(extra="ignore")

    payment_mandate: StrictStr
    checkout_jwt: StrictStr


def parse_body(body: bytes) -> tuple[str, str]:
    """The two body fields; 422 `request_invalid` with the field path as rule [Q2]."""
    try:
        parsed = _Body.model_validate_json(body)
    except ValidationError as exc:
        first = exc.errors()[0] if exc.errors() else {}
        rule = ".".join(str(part) for part in first.get("loc", ())) or "body"
        raise ApiError(
            422, ec.REQUEST_INVALID, rule=rule, message=str(first.get("msg", "invalid body"))
        ) from None
    return parsed.payment_mandate, parsed.checkout_jwt


# The token-expiry sweep (shared with the reconciler, T21).


async def expire_tokens(conn: AsyncConnection, now: int) -> int:
    """Expire every `issued` token past `expires_at`, in the caller's write transaction:
    the clear value is dropped, the reservation goes back to its set, the request's
    `live` goes to 0, one audit entry each (actor `system`). Returns how many expired."""
    expired = (
        await conn.execute(
            update(payment_tokens)
            .where(payment_tokens.c.state == ISSUED)
            .where(payment_tokens.c.expires_at <= now)
            .values(state=EXPIRED, ended_at=now, token_clear=None)
            .returning(
                payment_tokens.c.id, payment_tokens.c.payment_request_id, payment_tokens.c.amount
            )
        )
    ).all()
    for token in expired:
        await _give_back(conn, token.payment_request_id, int(token.amount))
        await audit.append(
            conn,
            at=now,
            actor=audit.ACTOR_SYSTEM,
            action=ACTION_TOKEN_EXPIRED,
            subject=token.payment_request_id,
            decision=EXPIRED,
            detail={"amount": int(token.amount)},
        )
    return len(expired)


async def _give_back(conn: AsyncConnection, payment_request_id: str, amount: int) -> None:
    """`reserved -= amount` on the request's set and `live=0` (section 4)."""
    set_id = (
        await conn.execute(
            select(payment_requests.c.mandate_set_id).where(
                payment_requests.c.id == payment_request_id
            )
        )
    ).scalar_one()
    await conn.execute(
        update(mandate_sets)
        .where(mandate_sets.c.id == set_id)
        .values(reserved=mandate_sets.c.reserved - amount)
    )
    await conn.execute(
        update(payment_requests).where(payment_requests.c.id == payment_request_id).values(live=0)
    )


# Reads.


async def _row_by_key(conn: AsyncConnection, agent_kid: str, idem_key: str) -> Any:
    return (
        await conn.execute(
            select(payment_requests)
            .where(payment_requests.c.agent_kid == agent_kid)
            .where(payment_requests.c.idem_key == idem_key)
        )
    ).first()


async def _row_by_id(conn: AsyncConnection, payment_request_id: str) -> Any:
    return (
        await conn.execute(
            select(payment_requests).where(payment_requests.c.id == payment_request_id)
        )
    ).first()


async def _token_of(conn: AsyncConnection, payment_request_id: str) -> Any:
    return (
        await conn.execute(
            select(payment_tokens).where(payment_tokens.c.payment_request_id == payment_request_id)
        )
    ).first()


async def _live_request(conn: AsyncConnection, transaction_id: str) -> checks.LiveRequest | None:
    row = (
        await conn.execute(
            select(payment_requests.c.id, payment_requests.c.agent_kid)
            .where(payment_requests.c.transaction_id == transaction_id)
            .where(payment_requests.c.live == 1)
        )
    ).first()
    return None if row is None else checks.LiveRequest(id=row.id, agent_kid=row.agent_kid)


async def _ledger(conn: AsyncConnection, mandate_set_id: str) -> checks.Ledger:
    row = (
        await conn.execute(
            select(mandate_sets.c.spent, mandate_sets.c.reserved, mandate_sets.c.budget_max).where(
                mandate_sets.c.id == mandate_set_id
            )
        )
    ).one()
    return checks.Ledger(spent=row.spent, reserved=row.reserved, budget_max=row.budget_max)


def _token_live(token: Any, now: int) -> bool:
    return token is not None and token.state == ISSUED and token.expires_at > now


def _token_state(token: Any, now: int) -> str:
    """The token's state as the agent sees it: an `issued` token past `expires_at` that
    the sweep has not reached yet is shown `expired`."""
    if token.state == ISSUED and token.expires_at <= now:
        return EXPIRED
    return str(token.state)


# Answers rebuilt from a row.


def _deny_error(row: Any, live_id: str | None) -> ApiError:
    extra: dict[str, Any] = {"payment_request_id": row.id, "status": DENIED}
    if row.error_receipt is not None:
        extra["receipt"] = row.error_receipt
    if live_id is not None:
        extra["live_payment_request_id"] = live_id
    return _deny_api_error(403, row.deny_code, row.deny_rule, row.message or "", extra)


def _deny_api_error(
    status: int, code: str, rule: str | None, message: str, extra: dict[str, Any]
) -> ApiError:
    """An `ApiError` whose body carries a top-level `status` member: `ApiError` takes
    `status` as its HTTP status, so the extras are set after construction."""
    error = ApiError(status, code, rule=rule, message=message)
    error.extra = extra
    return error


async def _answer_of_row(
    ctx: AppContext, conn: AsyncConnection, row: Any, now: int
) -> Answer | ApiError:
    """The first answer, rebuilt from the row [R4]: the first status code; a 201's token
    only while it is still `issued`, otherwise `null`; `status` is the row's current
    state (D3 row 10)."""
    if row.state == DENIED:
        live_id = None
        if row.deny_code == ec.TRANSACTION_REPLAYED and row.transaction_id is not None:
            live = await _live_request(conn, row.transaction_id)
            if live is not None and live.agent_kid == row.agent_kid:
                live_id = live.id
        return _deny_error(row, live_id)
    if row.state == ALLOWED:
        token = await _token_of(conn, row.id)
        return Answer(
            201,
            {
                "payment_request_id": row.id,
                "status": row.state,
                "token": token.token_clear if _token_live(token, now) else None,
                "token_expires_at": rfc3339(token.expires_at),
            },
        )
    return Answer(
        202,
        {
            "payment_request_id": row.id,
            "status": row.state,
            "approval_url": approval_url(ctx, row.id),
            "broken_limits": json.loads(row.broken_limits or "[]"),
            "approval_expires_at": rfc3339(row.approval_expires_at),
        },
        {"Retry-After": RETRY_AFTER_PENDING},
    )


async def view(
    ctx: AppContext, conn: AsyncConnection, row: Any, *, now: int, request_id: str
) -> dict[str, Any]:
    """The body of `GET /agent/v1/payment-requests/{id}` (CONTRACTS.md 3.5)."""
    body: dict[str, Any] = {"status": row.state}
    token = await _token_of(conn, row.id)
    if token is not None:
        if _token_live(token, now):
            body["token"] = token.token_clear
        body["token_expires_at"] = rfc3339(token.expires_at)
        body["token_state"] = _token_state(token, now)
        payment = (
            await conn.execute(
                select(payments.c.id, payments.c.state, payments.c.receipt).where(
                    payments.c.token_id == token.id
                )
            )
        ).first()
        if payment is not None:
            entry: dict[str, Any] = {"payment_id": payment.id, "status": payment.state}
            if payment.receipt is not None:
                entry["receipt"] = payment.receipt
            body["payment"] = entry
    if row.broken_limits is not None:
        body["broken_limits"] = json.loads(row.broken_limits)
    if row.state == DENIED:
        body["error"] = error_body(
            row.deny_code,
            request_id=request_id,
            rule=row.deny_rule,
            message=row.message or "",
            public_base_url=ctx.settings.public_base_url,
        )["error"]
    if row.approval_expires_at is not None:
        body["approval_expires_at"] = rfc3339(row.approval_expires_at)
    return body


async def read_payment_request(
    ctx: AppContext, payment_request_id: str, *, agent_kid: str, request_id: str
) -> dict[str, Any]:
    """`GET /agent/v1/payment-requests/{id}` on the read engine; 404 unless the request is
    this agent key's [R8a]."""
    async with ctx.engines.read.connect() as conn:
        row = await _row_by_id(conn, payment_request_id)
        if row is None or row.agent_kid != agent_kid:
            raise ApiError(404, ec.NOT_FOUND, message="no such payment request")
        return await view(ctx, conn, row, now=ctx.clock(), request_id=request_id)


# Audit.


async def _audit_request(
    conn: AsyncConnection,
    *,
    now: int,
    agent_kid: str,
    decision: str,
    subject: str | None = None,
    detail: dict[str, Any] | None = None,
) -> None:
    await audit.append(
        conn,
        at=now,
        actor=audit.agent_actor(agent_kid),
        action=ACTION_REQUEST,
        subject=subject,
        decision=decision,
        detail=detail or {},
    )


async def _audit_alone(
    ctx: AppContext, *, agent_kid: str, decision: str, detail: dict[str, Any]
) -> None:
    """An outcome that writes nothing but its audit entry (0c refusals, row 9's 503)."""
    async with ctx.engines.write.begin() as conn:
        await _audit_request(
            conn, now=ctx.clock(), agent_kid=agent_kid, decision=decision, detail=detail
        )


def _facts_detail(facts: checks.RequestFacts) -> dict[str, Any]:
    return {
        "mandate_set_id": facts.mandate_set_id,
        "shop_id": facts.shop_id,
        "checkout_id": facts.checkout_id,
        "amount": facts.amount,
        "currency": facts.currency,
    }


# POST /agent/v1/payment-requests.


@dataclass(frozen=True, slots=True)
class _Request:
    agent_kid: str
    idem_key: str
    request_hash: str
    payment_mandate: str
    checkout_jwt: str
    transaction_id: str | None
    inp: checks.CheckInput


async def request_payment(
    ctx: AppContext, *, agent_kid: str, idem_key: str, request_hash: str, body: bytes
) -> Answer:
    """`POST /agent/v1/payment-requests` after checks 0a and 0b. Returns a 201 or 202
    answer; raises `ApiError` for every other answer (403 deny with
    `payment_request_id`, `status` and `receipt`; 409 `card_not_saved`; 422; 503)."""
    async with ctx.engines.read.connect() as conn:
        existing = await _row_by_key(conn, agent_kid, idem_key)
        if existing is not None and existing.request_hash == request_hash:
            return _raise_or_return(await _answer_of_row(ctx, conn, existing, ctx.clock()))
    if existing is not None:
        await _audit_alone(ctx, agent_kid=agent_kid, decision=ec.IDEMPOTENCY_KEY_REUSED, detail={})
        raise _key_reused()
    try:
        payment_mandate, checkout_jwt = parse_body(body)
    except ApiError as exc:
        await _audit_alone(ctx, agent_kid=agent_kid, decision=exc.code, detail={"rule": exc.rule})
        raise
    inp = await _load(ctx, agent_kid, payment_mandate, checkout_jwt)
    request = _Request(
        agent_kid=agent_kid,
        idem_key=idem_key,
        request_hash=request_hash,
        payment_mandate=payment_mandate,
        checkout_jwt=checkout_jwt,
        transaction_id=checks.transaction_id_of(checkout_jwt),
        inp=inp,
    )
    try:
        result = await _decide(ctx, request)
    except IntegrityError:
        # A unique index refused the insert although the lookups under the write lock
        # found nothing: decide again; the lookups now find the winner [R4].
        result = await _decide(ctx, request)
    return _raise_or_return(result)


def _raise_or_return(result: Answer | ApiError) -> Answer:
    if isinstance(result, ApiError):
        raise result
    return result


def _key_reused() -> ApiError:
    return ApiError(
        422, ec.IDEMPOTENCY_KEY_REUSED, message="the key was used for another request body"
    )


async def _load(
    ctx: AppContext, agent_kid: str, payment_mandate: str, checkout_jwt: str
) -> checks.CheckInput:
    """Rows 1 to 17's state from the read engine, and row 9's gateway verdict."""
    digest = checks.open_payment_jwt_digest_of(payment_mandate)
    async with ctx.engines.read.connect() as conn:
        found = (
            await limits.mandate_set_by_open_payment_jwt_digest(conn, digest)
            if digest is not None
            else None
        )
        instrument = await limits.saved_instrument(conn)
    mandate_set = (
        None
        if found is None
        else checks.MandateSetRow(
            id=found.id,
            state=found.state,
            agent_kid=found.agent_kid,
            open_checkout=found.open_checkout,
            open_checkout_digest=found.open_checkout_digest,
            open_payment_jwt_digest=found.open_payment_jwt_digest,
            currency=found.currency,
        )
    )
    ledger = (
        checks.Ledger(spent=0, reserved=0, budget_max=None)
        if found is None
        else checks.Ledger(spent=found.spent, reserved=found.reserved, budget_max=found.budget_max)
    )
    inp = checks.CheckInput(
        keyid=agent_kid,
        payment_mandate=payment_mandate,
        checkout_jwt=checkout_jwt,
        mandate_set=mandate_set,
        card=None if instrument is None else checks.CardRow(id=instrument.id, state="saved"),
        registry=registry.shop_registry(ctx),
        gateway=None,
        ledger=ledger,
        live_request=None,
        issuer=ctx.settings.ap2_issuer,
        consent_keys={ctx.keys.consent_kid: public_jwk(ctx.keys.consent)},
        now=ctx.clock(),
    )
    shop = checks.shop_for_gateway(inp)
    if shop is None:
        return inp
    try:
        verdict = checks.GatewayVerdict(
            shop.id, checkout=await registry.verify_checkout(ctx, shop, checkout_jwt)
        )
    except Ap2Error as exc:
        verdict = checks.GatewayVerdict(shop.id, error=exc)
    except registry.GatewayUnreachable as exc:
        await _audit_alone(
            ctx,
            agent_kid=agent_kid,
            decision=ec.GATEWAY_UNREACHABLE,
            detail={"shop_id": shop.id},
        )
        raise ApiError(503, ec.GATEWAY_UNREACHABLE, message=str(exc)) from None
    return replace(inp, gateway=verdict)


async def _decide(ctx: AppContext, request: _Request) -> Answer | ApiError:
    """The write transaction of rows 18 to 22 (and the stored row of every deny)."""
    now = ctx.clock()
    async with ctx.engines.write.begin() as conn:
        await expire_tokens(conn, now)
        existing = await _row_by_key(conn, request.agent_kid, request.idem_key)
        if existing is not None:  # the same key won meanwhile [R4]
            if existing.request_hash != request.request_hash:
                await _audit_request(
                    conn, now=now, agent_kid=request.agent_kid, decision=ec.IDEMPOTENCY_KEY_REUSED
                )
                return _key_reused()
            return await _answer_of_row(ctx, conn, existing, now)
        inp = request.inp
        live = (
            await _live_request(conn, request.transaction_id)
            if request.transaction_id is not None
            else None
        )
        ledger = (
            await _ledger(conn, inp.mandate_set.id) if inp.mandate_set is not None else inp.ledger
        )
        outcome = checks.evaluate(replace(inp, ledger=ledger, live_request=live, now=now))
        match outcome:
            case checks.Deny():
                return await _persist_deny(ctx, conn, request, outcome, now)
            case checks.Pause():
                return await _persist_pause(
                    ctx, conn, request, outcome, list(outcome.broken_limits), now
                )
            case checks.Allow():
                return await _persist_allow(ctx, conn, request, outcome, now)


def _row_values(
    request: _Request, facts: checks.RequestFacts, *, payment_request_id: str, now: int
) -> dict[str, Any]:
    return {
        "id": payment_request_id,
        "mandate_set_id": facts.mandate_set_id,
        "agent_kid": request.agent_kid,
        "shop_id": facts.shop_id,
        "transaction_id": facts.transaction_id,
        "checkout_id": facts.checkout_id,
        "checkout_jwt": request.checkout_jwt,
        "amount": facts.amount,
        "currency": facts.currency,
        "closed_payment": facts.closed_payment,
        "closed_digest": facts.closed_digest,
        "idem_key": request.idem_key,
        "request_hash": request.request_hash,
        "created_at": now,
    }


async def _persist_deny(
    ctx: AppContext, conn: AsyncConnection, request: _Request, outcome: checks.Deny, now: int
) -> ApiError:
    detail = {**_facts_detail(outcome.facts), "row": outcome.row, "rule": outcome.rule}
    if not outcome.writes_row:  # row 17: audit only, no row, no receipt [Q5]
        await _audit_request(
            conn, now=now, agent_kid=request.agent_kid, decision=outcome.code, detail=detail
        )
        return ApiError(outcome.status, outcome.code, rule=outcome.rule, message=outcome.message)
    payment_request_id = new_payment_request_id()
    claims = outcome.error_receipt(
        iss=ctx.settings.ap2_issuer, iat=now, payment_id=payment_request_id
    )
    receipt = (
        None if claims is None else receipts.sign_receipt(claims, receipt_key=ctx.keys.receipt)
    )
    await conn.execute(
        payment_requests.insert().values(
            **_row_values(request, outcome.facts, payment_request_id=payment_request_id, now=now),
            state=DENIED,
            deny_code=outcome.code,
            deny_rule=outcome.rule,
            message=outcome.message,
            error_receipt=receipt,
            live=0,
            decided_at=now,
        )
    )
    await _audit_request(
        conn,
        now=now,
        agent_kid=request.agent_kid,
        decision=DENIED,
        subject=payment_request_id,
        detail={**detail, "code": outcome.code},
    )
    extra: dict[str, Any] = {"payment_request_id": payment_request_id, "status": DENIED}
    if receipt is not None:
        extra["receipt"] = receipt
    if outcome.live_payment_request_id is not None:
        extra["live_payment_request_id"] = outcome.live_payment_request_id
    if outcome.expected is not None:
        extra["expected"] = outcome.expected
    if outcome.received is not None:
        extra["received"] = outcome.received
    return _deny_api_error(outcome.status, outcome.code, outcome.rule, outcome.message, extra)


async def _persist_pause(
    ctx: AppContext,
    conn: AsyncConnection,
    request: _Request,
    outcome: checks.Pause | checks.Allow,
    broken: list[BrokenLimit],
    now: int,
) -> Answer:
    """`pending_approval`, `live=1`, nothing reserved [R1]."""
    payment_request_id = new_payment_request_id()
    broken_json = [limit.as_dict() for limit in broken]
    approval_expires_at = now + ctx.settings.approval_ttl_seconds
    await conn.execute(
        payment_requests.insert().values(
            **_row_values(request, outcome.facts, payment_request_id=payment_request_id, now=now),
            state=PENDING,
            broken_limits=json.dumps(broken_json),
            live=1,
            approval_expires_at=approval_expires_at,
        )
    )
    await _audit_request(
        conn,
        now=now,
        agent_kid=request.agent_kid,
        decision=PENDING,
        subject=payment_request_id,
        detail={**_facts_detail(outcome.facts), "broken_limits": broken_json},
    )
    return Answer(
        202,
        {
            "payment_request_id": payment_request_id,
            "status": PENDING,
            "approval_url": approval_url(ctx, payment_request_id),
            "broken_limits": broken_json,
            "approval_expires_at": rfc3339(approval_expires_at),
        },
        {"Retry-After": RETRY_AFTER_PENDING},
    )


async def _reserve(conn: AsyncConnection, mandate_set_id: str, amount: int) -> bool:
    """The conditional reserve of row 22 (section 4)."""
    reserved = (
        await conn.execute(
            update(mandate_sets)
            .where(mandate_sets.c.id == mandate_set_id)
            .where(mandate_sets.c.state == "active")
            .where(
                mandate_sets.c.budget_max.is_(None)
                | (
                    mandate_sets.c.spent + mandate_sets.c.reserved + amount
                    <= mandate_sets.c.budget_max
                )
            )
            .values(reserved=mandate_sets.c.reserved + amount)
            .returning(mandate_sets.c.id)
        )
    ).first()
    return reserved is not None


async def issue_token(
    ctx: AppContext,
    conn: AsyncConnection,
    *,
    payment_request_id: str,
    shop_id: str,
    transaction_id: str,
    amount: int,
    currency: str,
    card_id: str,
    now: int,
) -> tuple[str, int]:
    """Insert an `issued` token in the caller's write transaction, bound to `card_id` [R6]
    and living `TOKEN_TTL_SECONDS`. Used by row 22 and by an approval Yes (T19). Returns
    the token text and its `expires_at`."""
    token = new_token()
    expires_at = now + ctx.settings.token_ttl_seconds
    await conn.execute(
        payment_tokens.insert().values(
            id=token_id_of(token),
            token_clear=token,
            payment_request_id=payment_request_id,
            shop_id=shop_id,
            transaction_id=transaction_id,
            amount=amount,
            currency=currency,
            card_id=card_id,
            state=ISSUED,
            issued_at=now,
            expires_at=expires_at,
        )
    )
    return token, expires_at


async def _persist_allow(
    ctx: AppContext, conn: AsyncConnection, request: _Request, outcome: checks.Allow, now: int
) -> Answer:
    if not await _reserve(conn, outcome.mandate_set_id, outcome.amount):
        ledger = await _ledger(conn, outcome.mandate_set_id)
        if ledger.budget_max is None:
            raise RuntimeError("the reserve refused a set without a budget")
        budget = BrokenLimit(
            PAYMENT_BUDGET,
            ledger.budget_max,
            outcome.amount,
            spent=ledger.spent,
            remaining=max(0, ledger.budget_max - ledger.spent - ledger.reserved),
        )
        return await _persist_pause(ctx, conn, request, outcome, [budget], now)
    payment_request_id = new_payment_request_id()
    await conn.execute(
        payment_requests.insert().values(
            **_row_values(request, outcome.facts, payment_request_id=payment_request_id, now=now),
            state=ALLOWED,
            live=1,
            decided_at=now,
        )
    )
    token, expires_at = await issue_token(
        ctx,
        conn,
        payment_request_id=payment_request_id,
        shop_id=outcome.shop.id,
        transaction_id=outcome.transaction_id,
        amount=outcome.amount,
        currency=outcome.currency,
        card_id=outcome.card_id,
        now=now,
    )
    await _audit_request(
        conn,
        now=now,
        agent_kid=request.agent_kid,
        decision=ALLOWED,
        subject=payment_request_id,
        detail={**_facts_detail(outcome.facts), "card_id": outcome.card_id},
    )
    return Answer(
        201,
        {
            "payment_request_id": payment_request_id,
            "status": ALLOWED,
            "token": token,
            "token_expires_at": rfc3339(expires_at),
        },
    )


# Release: the agent's `release` and the shop's `void` [R8a].


@dataclass(frozen=True, slots=True)
class ReleaseResult:
    """What a release found and did.

    - `token_state`: the token's state after the call (`released` when it was `issued`;
      `redeemed` or `expired` are left as they are), None when the request has no token.
    - `request_state`: the request's state after the call (`refused` when it was
      `pending_approval` and had no token).
    - `changed`: this call moved something.
    """

    payment_request_id: str
    request_state: str
    token_state: str | None
    changed: bool


async def release_in(
    conn: AsyncConnection,
    *,
    now: int,
    reason: str,
    payment_request_id: str | None = None,
    token_id: str | None = None,
    agent_kid: str | None = None,
    shop_id: str | None = None,
) -> ReleaseResult | None:
    """Release inside the caller's write transaction. Name the request by
    `payment_request_id` (agent) or by `token_id` (SHA-256 hex of the token, shop), and the
    caller by `agent_kid` or `shop_id`. Returns None when the request or token does not
    exist or is not the caller's (answer 404).

    Runs the token-expiry sweep first, so a token past `expires_at` is `expired`, not
    released. An `issued` token becomes `released` (`end_reason` = `reason`, clear value
    dropped), its reservation returns and `live` goes to 0. A `pending_approval` request
    with no token becomes `refused` (reason `released_by_agent`, stored in `message`),
    `live=0`, nothing returned (D3 row 17). Anything else is left as it is.
    """
    if (payment_request_id is None) == (token_id is None):
        raise ValueError("name exactly one of payment_request_id and token_id")
    if (agent_kid is None) == (shop_id is None):
        raise ValueError("name exactly one of agent_kid and shop_id")
    await expire_tokens(conn, now)
    if token_id is not None:
        token = (
            await conn.execute(select(payment_tokens).where(payment_tokens.c.id == token_id))
        ).first()
        if token is None:
            return None
        row = await _row_by_id(conn, token.payment_request_id)
    else:
        row = await _row_by_id(conn, payment_request_id or "")
        if row is None:
            return None
        token = await _token_of(conn, row.id)
    if agent_kid is not None and row.agent_kid != agent_kid:
        return None
    if shop_id is not None and (token is None or token.shop_id != shop_id):
        return None
    actor = (
        audit.agent_actor(agent_kid) if agent_kid is not None else audit.shop_actor(shop_id or "")
    )
    if token is not None:
        if token.state != ISSUED:
            return ReleaseResult(row.id, row.state, str(token.state), False)
        gate = (
            update(payment_tokens)
            .where(payment_tokens.c.id == token.id)
            .where(payment_tokens.c.state == ISSUED)
            .values(state=RELEASED, ended_at=now, end_reason=reason, token_clear=None)
            .returning(payment_tokens.c.amount)
        )
        if shop_id is not None:
            gate = gate.where(payment_tokens.c.shop_id == shop_id)
        released = (await conn.execute(gate)).first()
        if released is None:  # cannot happen under BEGIN IMMEDIATE
            raise RuntimeError("release gate lost")
        await _give_back(conn, row.id, int(released.amount))
        await audit.append(
            conn,
            at=now,
            actor=actor,
            action=ACTION_TOKEN_RELEASED,
            subject=row.id,
            decision=RELEASED,
            detail={"amount": int(released.amount), "reason": reason},
        )
        return ReleaseResult(row.id, row.state, RELEASED, True)
    if row.state != PENDING:
        return ReleaseResult(row.id, row.state, None, False)
    refused = (
        await conn.execute(
            update(payment_requests)
            .where(payment_requests.c.id == row.id)
            .where(payment_requests.c.state == PENDING)
            .values(state=REFUSED, decided_at=now, live=0, message=RELEASED_BY_AGENT)
            .returning(payment_requests.c.id)
        )
    ).first()
    if refused is None:
        raise RuntimeError("refuse gate lost")
    await audit.append(
        conn,
        at=now,
        actor=actor,
        action=ACTION_REQUEST_RELEASED,
        subject=row.id,
        decision=REFUSED,
        detail={"reason": RELEASED_BY_AGENT},
    )
    return ReleaseResult(row.id, REFUSED, None, True)


async def release(
    ctx: AppContext,
    *,
    reason: str,
    payment_request_id: str | None = None,
    token_id: str | None = None,
    agent_kid: str | None = None,
    shop_id: str | None = None,
) -> ReleaseResult | None:
    """`release_in` in its own write transaction. The shop's void (T21) calls
    `release(ctx, token_id=token_id_of(token), shop_id=shop.id, reason=...)`."""
    async with ctx.engines.write.begin() as conn:
        return await release_in(
            conn,
            now=ctx.clock(),
            reason=reason,
            payment_request_id=payment_request_id,
            token_id=token_id,
            agent_kid=agent_kid,
            shop_id=shop_id,
        )


async def release_view(
    ctx: AppContext, conn: AsyncConnection, payment_request_id: str, *, request_id: str
) -> dict[str, Any]:
    """The GET body of a request, read in the caller's transaction."""
    row = await _row_by_id(conn, payment_request_id)
    return await view(ctx, conn, row, now=ctx.clock(), request_id=request_id)
