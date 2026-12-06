"""The mock shopping agent: its own ES256 key, every agent-door call signed (RFC 9421).

It calls the layer's agent door as CONTRACTS.md sections 3 to 5 describe, and the
stand-in gateway for checkouts. It builds both chains with `ap2_mandates.mandates`.
Decisions (what to print, whether to wait or approve) belong to the scenarios.
"""

import asyncio
import time
import uuid
from collections.abc import Callable
from dataclasses import dataclass
from datetime import datetime
from typing import Any, Self

import httpx2

from ap2_mandates import checkout_jwt, keys, mandates
from ap2_mandates.constraints import Payee, PaymentAmount, PaymentInstrument
from ap2_mandates.httpsig import SignAuth
from ap2_mandates.keys import Jwk
from mock_client.output import StepFailed

AGENT = "/agent/v1"


def real_clock() -> int:
    return int(time.time())


def epoch(rfc3339: str) -> float:
    """RFC 3339 with `Z` (CONTRACTS.md section 1) to epoch seconds."""
    return datetime.fromisoformat(rfc3339).timestamp()


@dataclass(frozen=True, slots=True)
class Shop:
    """One entry of `GET /agent/v1/shops`."""

    id: str
    name: str
    website: str
    gateway_url: str


@dataclass(frozen=True, slots=True)
class Proposal:
    """The 201 of `POST /agent/v1/limits/proposals`."""

    proposal_id: str
    confirm_url: str
    expires_at: str
    issuer: str


@dataclass(frozen=True, slots=True)
class Limits:
    """A confirmed proposal: both open mandates as issued, the card, and `issuer`."""

    proposal_id: str
    mandate_set_id: str
    open_checkout: str
    open_payment: str
    instrument: PaymentInstrument
    issuer: str


@dataclass(frozen=True, slots=True)
class Purchase:
    """One checkout and the two chains closed for it."""

    shop: Shop
    checkout: dict[str, Any]
    checkout_jwt: str
    transaction_id: str
    amount: int
    currency: str
    checkout_chain: str
    payment_chain: str


@dataclass(frozen=True, slots=True)
class Answer:
    """An answer of the layer: status code, JSON body (empty when unreadable), request id."""

    status_code: int
    body: dict[str, Any]
    request_id: str | None

    @classmethod
    def of(cls, response: httpx2.Response) -> Self:
        try:
            body = response.json()
        except ValueError:
            body = {}
        return cls(
            response.status_code,
            body if isinstance(body, dict) else {},
            response.headers.get("x-request-id"),
        )


def checkout_total(checkout: dict[str, Any]) -> int:
    """The checkout's `totals` entry of type `total` (minor units)."""
    for entry in checkout.get("totals", []):
        if isinstance(entry, dict) and entry.get("type") == "total":
            return int(entry["amount"])
    raise StepFailed("the checkout has no totals entry of type total")


class MockAgent:
    """Agent-door calls through `layer` (an `httpx2.AsyncClient` whose `base_url` is the
    layer) and gateway calls through `gateway` (absolute URLs from `GET /shops`)."""

    def __init__(
        self,
        key: Jwk,
        *,
        layer: httpx2.AsyncClient,
        gateway: httpx2.AsyncClient,
        clock: Callable[[], int] = real_clock,
    ) -> None:
        self.key = key
        self.public = keys.public_jwk(key)
        self.keyid = keys.kid_of(key)
        self.layer = layer
        self.gateway = gateway
        self.clock = clock
        # No `alg` parameter: an agent key that also signs UCP requests (CONTRACTS.md 4).
        self._auth = SignAuth(key, include_alg=False)

    async def _get(self, path: str) -> httpx2.Response:
        return await self.layer.get(path, auth=self._auth)

    async def _post(self, path: str, body: dict[str, Any], key: str | None) -> httpx2.Response:
        headers = {"Idempotency-Key": key or str(uuid.uuid4())}
        return await self.layer.post(path, json=body, headers=headers, auth=self._auth)

    async def list_shops(self) -> list[Shop]:
        """`GET /agent/v1/shops` (unsigned by contract; signing it does no harm)."""
        response = await self._get(f"{AGENT}/shops")
        if response.status_code != 200:
            raise StepFailed.from_response("list shops", response)
        return [
            Shop(s["id"], s["name"], s.get("website", ""), s["gateway_url"])
            for s in response.json()["shops"]
        ]

    async def propose(
        self,
        *,
        amount_max: int,
        shop_ids: list[str],
        budget_max: int | None = None,
        amount_min: int | None = None,
        valid_days: int = 7,
        note: str | None = None,
        idempotency_key: str | None = None,
    ) -> Proposal:
        """`POST /agent/v1/limits/proposals`, kind `general`, currency GEL."""
        body: dict[str, Any] = {
            "agent_jwk": self.public,
            "kind": "general",
            "currency": "GEL",
            "amount_max": amount_max,
            "budget_max": budget_max,
            "shop_ids": shop_ids,
            "valid_days": valid_days,
        }
        if amount_min is not None:
            body["amount_min"] = amount_min
        if note is not None:
            body["note"] = note
        response = await self._post(f"{AGENT}/limits/proposals", body, idempotency_key)
        if response.status_code != 201:
            raise StepFailed.from_response("propose limits", response)
        data = response.json()
        return Proposal(
            data["proposal_id"], data["confirm_url"], data["expires_at"], data["issuer"]
        )

    async def read_proposal(self, proposal_id: str) -> dict[str, Any]:
        response = await self._get(f"{AGENT}/limits/proposals/{proposal_id}")
        if response.status_code != 200:
            raise StepFailed.from_response("read the proposal", response)
        return response.json()

    async def wait_for_limits(self, proposal: Proposal, *, poll_seconds: float) -> Limits:
        """Poll the proposal until it is not `proposed` [CONTRACTS.md 3.3]; StepFailed when
        it is refused or expires during the wait (exit status 1, part 04 9.5)."""
        deadline = epoch(proposal.expires_at)
        while True:
            data = await self.read_proposal(proposal.proposal_id)
            status = data.get("status")
            if status == "confirmed":
                return self.limits_of(proposal.proposal_id, data)
            if status != "proposed":
                raise StepFailed(f"the proposal is {status}")
            if time.time() > deadline:
                raise StepFailed("the proposal expired while waiting")
            await asyncio.sleep(poll_seconds)

    @staticmethod
    def limits_of(proposal_id: str, data: dict[str, Any]) -> Limits:
        return Limits(
            proposal_id=proposal_id,
            mandate_set_id=data["mandate_set_id"],
            open_checkout=data["mandates"]["checkout"],
            open_payment=data["mandates"]["payment"],
            instrument=PaymentInstrument.model_validate(data["instrument"]),
            issuer=data["issuer"],
        )

    async def create_checkout(self, shop: Shop, lines: list[dict[str, Any]]) -> dict[str, Any]:
        """`POST <gateway_url>/checkout-sessions` at the stand-in gateway; `lines` are
        `{"id", "title", "price", "quantity"}` with prices in minor units."""
        body = {
            "line_items": [
                {
                    "item": {"id": ln["id"], "title": ln["title"], "price": ln["price"]},
                    "quantity": ln["quantity"],
                }
                for ln in lines
            ]
        }
        response = await self.gateway.post(f"{shop.gateway_url}/checkout-sessions", json=body)
        if response.status_code != 201:
            raise StepFailed(f"the gateway answered HTTP {response.status_code}")
        return response.json()

    def close(self, limits: Limits, shop: Shop, checkout: dict[str, Any]) -> Purchase:
        """Attach the gateway's signature, then close both open mandates (section 5):
        checkout hop `aud` = the gateway's base URL; payment hop `aud` = `issuer`,
        `nonce` = `transaction_id`."""
        jwt = checkout_jwt.attach(checkout, checkout["ap2"]["merchant_authorization"])
        transaction_id = checkout_jwt.checkout_hash(jwt)
        amount = checkout_total(checkout)
        currency = str(checkout["currency"])
        now = self.clock()
        checkout_chain = mandates.close_checkout(
            limits.open_checkout,
            agent_key=self.key,
            checkout_jwt=jwt,
            aud=shop.gateway_url,
            now=now,
        )
        payment_chain = mandates.close_payment(
            limits.open_payment,
            agent_key=self.key,
            transaction_id=transaction_id,
            payee=Payee(id=shop.id, name=shop.name, website=shop.website or None),
            payment_amount=PaymentAmount(amount=amount, currency=currency),
            payment_instrument=limits.instrument,
            aud=limits.issuer,
            now=now,
        )
        return Purchase(
            shop, checkout, jwt, transaction_id, amount, currency, checkout_chain, payment_chain
        )

    async def request_payment(
        self, purchase: Purchase, *, idempotency_key: str | None = None
    ) -> Answer:
        """`POST /agent/v1/payment-requests`; the caller maps 201, 202 and 403."""
        body = {"payment_mandate": purchase.payment_chain, "checkout_jwt": purchase.checkout_jwt}
        return Answer.of(await self._post(f"{AGENT}/payment-requests", body, idempotency_key))

    async def read_payment_request(self, payment_request_id: str) -> dict[str, Any]:
        response = await self._get(f"{AGENT}/payment-requests/{payment_request_id}")
        if response.status_code != 200:
            raise StepFailed.from_response("read the payment request", response)
        return response.json()

    async def wait_for_approval(
        self, payment_request_id: str, approval_expires_at: str, *, poll_seconds: float
    ) -> dict[str, Any]:
        """Poll the payment request until it is not `pending_approval` [CONTRACTS.md 3.4];
        StepFailed when the approval expires during the wait."""
        deadline = epoch(approval_expires_at)
        while True:
            data = await self.read_payment_request(payment_request_id)
            if data.get("status") != "pending_approval":
                return data
            if time.time() > deadline:
                raise StepFailed("the approval expired while waiting")
            await asyncio.sleep(poll_seconds)

    async def release(
        self, payment_request_id: str, reason: str = "complete_refused"
    ) -> dict[str, Any]:
        """`POST /agent/v1/payment-requests/{id}/release`."""
        response = await self._post(
            f"{AGENT}/payment-requests/{payment_request_id}/release", {"reason": reason}, None
        )
        if response.status_code != 200:
            raise StepFailed.from_response("release the token", response)
        return response.json()
