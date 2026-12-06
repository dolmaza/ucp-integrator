"""Fixtures for the shop-door tests.

- `issue_token(ctx, ...)`: writes the rows T15b writes for an issued token (proposal,
  mandate set with the amount reserved, `allowed` payment request with `live=1`, token in
  `issued` with `card_id` = the saved card, id = SHA-256 hex of the token text). Returns an
  `Issued` with the token text, the checkout hash and the ids.
- `save_card(ctx)`: a saved card with a saved-card token.
- `FakeFlitt`: Flitt's charge and status endpoints behind `httpx2.MockTransport`; each
  answer is steered per test.
- `shop_app` / `shop_client`: an app with `FLITT_CHARGE_MODE=real` whose Flitt calls go to
  `fake_flitt`, with a registry of shops A and B. `sim_app` / `sim_client`: simulated mode.
- `ledger_ok(ctx)`: asserts the invariant of part 02, section 4 for every mandate set.
"""

import asyncio
import hashlib
import json
import secrets
import uuid
from collections.abc import AsyncIterator, Awaitable, Callable
from dataclasses import dataclass
from pathlib import Path
from typing import Any

import httpx2
import pytest
from fastapi import FastAPI
from sqlalchemy import func, select

from ap2_mandates.hashing import sd_hash
from flitt_ap2_layer.context import AppContext, get_context
from flitt_ap2_layer.db.schema import (
    cards,
    mandate_sets,
    payment_requests,
    payment_tokens,
    payments,
    proposals,
    refunds,
)
from flitt_ap2_layer.flitt.signature import build_signature

SECRET = "test"
RECTOKEN = "rt-secret-9f8e7d6c5b4a39281706f5e4d3c2b1a0"
SHOP_A = "mock-gateway-a.localhost"
SHOP_B = "mock-gateway-b.localhost"
KEY_A = "dev-shop-a-key-not-a-secret"
KEY_B = "dev-shop-b-key-not-a-secret"
AUTH_A = {"Authorization": f"Bearer {KEY_A}"}
AUTH_B = {"Authorization": f"Bearer {KEY_B}"}

REGISTRY = """
[[shop]]
id = "mock-gateway-a.localhost"
name = "Shop A"
website = "http://mock-gateway-a.localhost:8091"
gateway_url = "http://mock-gateway-a.localhost:8091"
gateway_profile_url = "http://mock-gateway-a.localhost:8091/.well-known/ucp"
shop_key_sha256 = "c4def98bbf291102c40130938a9bc5a9a94515502f8e3efa2fa7270a6c532093"

[[shop]]
id = "mock-gateway-b.localhost"
name = "Shop B"
website = "http://mock-gateway-b.localhost:8091"
gateway_url = "http://mock-gateway-b.localhost:8091"
gateway_profile_url = "http://mock-gateway-b.localhost:8091/.well-known/ucp"
shop_key_sha256 = "6392095cead4f454457241de94b83ecceaefd036f10e56f6d1084bce4cc1bec3"
"""


@dataclass(frozen=True)
class Issued:
    token: str
    checkout_hash: str
    amount: int
    currency: str
    token_id: str
    payment_request_id: str
    mandate_set_id: str
    card_id: str
    reference: str

    def body(self, **changes: Any) -> dict[str, Any]:
        body = {
            "token": self.token,
            "checkout_hash": self.checkout_hash,
            "amount": self.amount,
            "currency": self.currency,
            "shop_order_ref": "order-1042",
        }
        body.update(changes)
        return body


async def save_card(ctx: AppContext, *, simulated: bool = False) -> str:
    card_id = f"card_{uuid.uuid4().hex}"
    async with ctx.engines.write.begin() as conn:
        await conn.execute(
            cards.insert().values(
                id=card_id,
                flitt_order_id=f"gaia26-save-{uuid.uuid4().hex}",
                state="saved",
                rectoken=RECTOKEN,
                masked_card="444455XXXXXX1111",
                simulated=int(simulated),
                created_at=ctx.clock(),
                saved_at=ctx.clock(),
            )
        )
    return card_id


async def issue_token(
    ctx: AppContext,
    *,
    card_id: str,
    shop_id: str = SHOP_A,
    amount: int = 8000,
    currency: str = "GEL",
    budget_max: int | None = 100_000,
    expires_in: int = 600,
    approval_mandate: str | None = None,
) -> Issued:
    """Write an issued token exactly as T15b leaves it (part 02, sections 3.1, 3.2, 4)."""
    now = ctx.clock()
    suffix = uuid.uuid4().hex
    token = "ap2t_" + secrets.token_urlsafe(32)
    token_id = hashlib.sha256(token.encode()).hexdigest()
    checkout_hash = sd_hash(f"checkout-{suffix}")
    reference = sd_hash(f"closing-hop-{suffix}~")
    proposal_id, ms_id, pr_id = f"lp_{suffix}", f"ms_{suffix}", f"pr_{suffix}"
    async with ctx.engines.write.begin() as conn:
        await conn.execute(
            proposals.insert().values(
                id=proposal_id,
                agent_kid="agent-kid",
                agent_jwk="{}",
                kind="general",
                limits="{}",
                state="confirmed",
                created_at=now,
                expires_at=now + 1800,
            )
        )
        await conn.execute(
            mandate_sets.insert().values(
                id=ms_id,
                proposal_id=proposal_id,
                kind="general",
                agent_kid="agent-kid",
                agent_jwk="{}",
                open_checkout="oc",
                open_checkout_digest=f"ocd-{suffix}",
                open_payment="op",
                open_payment_jwt_digest=f"opd-{suffix}",
                currency=currency,
                budget_max=budget_max,
                spent=0,
                reserved=amount,
                state="active",
                exp=now + 7 * 86400,
                created_at=now,
            )
        )
        await conn.execute(
            payment_requests.insert().values(
                id=pr_id,
                mandate_set_id=ms_id,
                agent_kid="agent-kid",
                shop_id=shop_id,
                transaction_id=checkout_hash,
                checkout_jwt="h.p.s",
                amount=amount,
                currency=currency,
                closed_payment="closed-chain",
                closed_digest=reference,
                approval_mandate=approval_mandate,
                state="approved" if approval_mandate else "allowed",
                live=1,
                idem_key=str(uuid.uuid4()),
                request_hash="rh",
                created_at=now,
            )
        )
        await conn.execute(
            payment_tokens.insert().values(
                id=token_id,
                token_clear=token,
                payment_request_id=pr_id,
                shop_id=shop_id,
                transaction_id=checkout_hash,
                amount=amount,
                currency=currency,
                card_id=card_id,
                state="issued",
                issued_at=now,
                expires_at=now + expires_in,
            )
        )
    return Issued(
        token, checkout_hash, amount, currency, token_id, pr_id, ms_id, card_id, reference
    )


async def _sum(conn: Any, stmt: Any) -> int:
    return int((await conn.execute(stmt)).scalar_one())


async def ledger_ok(ctx: AppContext) -> None:
    """`reserved` = issued tokens + `charging` and `needs_review` payments; `spent` =
    charged amounts minus done refunds (part 02, section 4; D2 row 23)."""
    async with ctx.engines.read.connect() as conn:
        sets = (await conn.execute(select(mandate_sets))).mappings().all()
        for ms in sets:
            issued = await _sum(
                conn,
                select(func.coalesce(func.sum(payment_tokens.c.amount), 0))
                .join(
                    payment_requests,
                    payment_requests.c.id == payment_tokens.c.payment_request_id,
                )
                .where(
                    payment_requests.c.mandate_set_id == ms["id"],
                    payment_tokens.c.state == "issued",
                ),
            )
            open_ = await _sum(
                conn,
                select(func.coalesce(func.sum(payments.c.amount), 0)).where(
                    payments.c.mandate_set_id == ms["id"],
                    payments.c.state.in_(("charging", "needs_review")),
                ),
            )
            charged = await _sum(
                conn,
                select(func.coalesce(func.sum(payments.c.amount), 0)).where(
                    payments.c.mandate_set_id == ms["id"],
                    payments.c.state.in_(("charged", "refunded")),
                ),
            )
            refunded = await _sum(
                conn,
                select(func.coalesce(func.sum(refunds.c.amount), 0))
                .join(payments, payments.c.id == refunds.c.payment_id)
                .where(payments.c.mandate_set_id == ms["id"], refunds.c.state == "done"),
            )
            assert ms["reserved"] == issued + open_, dict(ms)
            assert ms["spent"] == charged - refunded, dict(ms)


class FakeFlitt:
    """Flitt's `recurring` and `status` endpoints, faked.

    `charge` and `status` pick the answer: `"approved"`, `"declined"`, `"processing"`,
    `"timeout"` (read timeout), `"refused"` (connection refused), `"rejected"` (failure,
    code 1013), `"not_found"` (failure, code 1018), `"other_amount"`, `"other_order"`.
    `charge_gate`: when set, the charge waits on it before answering.
    """

    def __init__(self) -> None:
        self.calls: list[tuple[str, dict[str, Any]]] = []
        self.charge = "approved"
        self.status = "approved"
        self.charge_gate: asyncio.Event | None = None
        self.charge_seen = asyncio.Event()
        self.transport = httpx2.MockTransport(self.handle)

    def paths(self) -> list[str]:
        return [path for path, _ in self.calls]

    def charges(self) -> int:
        return self.paths().count("/api/recurring")

    def _answer(self, kind: str, sent: dict[str, Any], amount: int | None) -> httpx2.Response:
        order_id = sent["order_id"]
        if kind == "timeout":
            raise httpx2.ReadTimeout("read timed out")
        if kind == "refused":
            raise httpx2.ConnectError("connection refused")
        if kind in ("rejected", "not_found"):
            code, text = (
                ("1013", "Duplicate order_id")
                if kind == "rejected"
                else (
                    "1018",
                    "Order not found",
                )
            )
            failure = {"response_status": "failure", "error_code": code, "error_message": text}
            return httpx2.Response(200, json={"response": failure})
        order_status = kind if kind in ("approved", "declined", "processing") else "approved"
        fields: dict[str, Any] = {
            "order_id": "gaia26-pay-other" if kind == "other_order" else order_id,
            "merchant_id": 1549901,
            "order_status": order_status,
            "response_status": "success",
            "amount": (amount or 0) + (1 if kind == "other_amount" else 0),
            "currency": "GEL",
            "payment_id": "908070",
            "rrn": "123456789012",
            "rectoken": RECTOKEN,
            "response_signature_string": f"**********|{RECTOKEN}|...",
        }
        fields["signature"] = build_signature(fields, SECRET)
        return httpx2.Response(200, json={"response": fields})

    async def handle(self, request: httpx2.Request) -> httpx2.Response:
        sent = json.loads(request.content)["request"]
        path = request.url.path
        self.calls.append((path, sent))
        if path == "/api/recurring":
            self.charge_seen.set()
            if self.charge_gate is not None:
                await self.charge_gate.wait()
            self.last_amount = int(sent["amount"])
            return self._answer(self.charge, sent, self.last_amount)
        if path == "/api/status/order_id":
            return self._answer(self.status, sent, getattr(self, "last_amount", None))
        return httpx2.Response(404)


@pytest.fixture
def fake_flitt() -> FakeFlitt:
    return FakeFlitt()


@pytest.fixture
def shop_settings(make_settings: Callable[..., Any], tmp_path: Path) -> Callable[..., Any]:
    registry = tmp_path / "shops.two.toml"
    registry.write_text(REGISTRY, encoding="utf-8")

    def factory(**overrides: Any) -> Any:
        values: dict[str, Any] = {"shop_registry_path": registry, "flitt_charge_mode": "real"}
        values.update(overrides)
        return make_settings(**values)

    return factory


@pytest.fixture
async def shop_app(
    make_app: Callable[..., Awaitable[FastAPI]],
    shop_settings: Callable[..., Any],
    fake_flitt: FakeFlitt,
) -> FastAPI:
    return await make_app(shop_settings(), transport=fake_flitt.transport)


@pytest.fixture
def shop_ctx(shop_app: FastAPI) -> AppContext:
    return get_context(shop_app)


async def _client(app: FastAPI) -> AsyncIterator[httpx2.AsyncClient]:
    transport = httpx2.ASGITransport(app=app, raise_app_exceptions=False)
    async with httpx2.AsyncClient(transport=transport, base_url="http://localhost:8090") as c:
        yield c


@pytest.fixture
async def shop_client(shop_app: FastAPI) -> AsyncIterator[httpx2.AsyncClient]:
    async for c in _client(shop_app):
        yield c


@pytest.fixture
async def sim_app(
    make_app: Callable[..., Awaitable[FastAPI]], shop_settings: Callable[..., Any]
) -> FastAPI:
    return await make_app(shop_settings(flitt_charge_mode="simulated"))


@pytest.fixture
async def sim_client(sim_app: FastAPI) -> AsyncIterator[httpx2.AsyncClient]:
    async for c in _client(sim_app):
        yield c


@pytest.fixture
async def issued(shop_ctx: AppContext) -> Issued:
    return await issue_token(shop_ctx, card_id=await save_card(shop_ctx))


@pytest.fixture
def issue() -> Callable[..., Awaitable[Issued]]:
    """`await issue(ctx, card_id=..., ...)`: see `issue_token`."""
    return issue_token


@pytest.fixture
def card() -> Callable[..., Awaitable[str]]:
    """`await card(ctx)`: see `save_card`."""
    return save_card


@pytest.fixture
def ledger() -> Callable[[AppContext], Awaitable[None]]:
    """`await ledger(ctx)`: see `ledger_ok`."""
    return ledger_ok
