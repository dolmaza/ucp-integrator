"""The mock shop: calls the shop door with its shop key (Bearer) and applies the
contract's mapping of answers (CONTRACTS.md sections 6 and 7).

- Only 200 means paid. A 200 whose status is not `charged` fails the scenario.
- A 202, a timeout, an unreadable body or an error with `side_effects: "unknown"` puts
  the order on hold: the shop reads `GET /shop/v1/payments/{id}` until the status is
  final, or, with no payment id yet, sends the same charge again (idempotent by token).
- An error with `side_effects: "none"` and `retryable: true` is sent once more.
- Every wait is `poll_seconds` (2 by default, which is every `Retry-After` the contract
  gives, or longer).
- 402 `charge_declined` is a decline; any other error is a failure.
"""

import asyncio
import time
import uuid
from dataclasses import dataclass
from typing import Any, Literal

import httpx2

from ap2_mandates import receipts
from mock_client.output import StepFailed

SHOP = "/shop/v1"
FINAL = {"charged", "declined", "refunded"}

type Kind = Literal["paid", "declined", "failed", "on_hold"]


@dataclass(frozen=True, slots=True)
class ChargeOutcome:
    """What the shop concluded from a charge. `error` and `request_id` are set for a
    failure; `payment_id` whenever the layer named one."""

    kind: Kind
    payment_id: str | None = None
    receipt: str | None = None
    simulated: bool | None = None
    decline_reason: str | None = None
    error: dict[str, Any] | None = None
    request_id: str | None = None
    attempts: int = 1

    def failure(self, what: str) -> StepFailed:
        """The step failure for an outcome that is not `paid`."""
        message = {
            "declined": f"{what}: declined ({self.decline_reason or 'no reason given'})",
            "on_hold": f"{what}: still on hold after the wait; the order stays on hold",
            "failed": f"{what}: failed",
        }.get(self.kind, what)
        if self.error is not None:
            return StepFailed.from_error(message, self.error, self.request_id)
        return StepFailed(message, request_id=self.request_id)


@dataclass(frozen=True, slots=True)
class RefundOutcome:
    kind: Literal["done", "failed", "pending"]
    refund_id: str | None = None
    record: str | None = None
    error: dict[str, Any] | None = None
    request_id: str | None = None


class MockShop:
    """One stand-in shop. `layer` is an `httpx2.AsyncClient` whose `base_url` is the layer."""

    def __init__(
        self,
        shop_id: str,
        shop_key: str,
        *,
        layer: httpx2.AsyncClient,
        poll_seconds: float = 2.0,
        hold_timeout_seconds: float = 60.0,
        charge_timeout_seconds: float = 9.0,
    ) -> None:
        self.shop_id = shop_id
        self.layer = layer
        self._headers = {"Authorization": f"Bearer {shop_key}"}
        self.poll_seconds = poll_seconds
        self.hold_timeout_seconds = hold_timeout_seconds
        self.charge_timeout_seconds = charge_timeout_seconds

    async def charge(
        self, *, token: str, checkout_hash: str, amount: int, currency: str, order_ref: str
    ) -> ChargeOutcome:
        """`POST /shop/v1/charges`, mapped by CONTRACTS.md section 7."""
        body = {
            "token": token,
            "checkout_hash": checkout_hash,
            "amount": amount,
            "currency": currency,
            "shop_order_ref": order_ref,
        }
        deadline = time.monotonic() + self.hold_timeout_seconds
        attempts = 0
        retried = False
        while True:
            attempts += 1
            try:
                response = await self.layer.post(
                    f"{SHOP}/charges",
                    json=body,
                    headers=self._headers,
                    timeout=self.charge_timeout_seconds,
                )
            except httpx2.TimeoutException:
                response = None
            answer = _classify(response)
            if answer.kind == "retry" and not retried:
                retried = True
                await asyncio.sleep(self.poll_seconds)
                continue
            if answer.kind == "retry":
                return answer.outcome("failed", attempts)
            if answer.kind != "hold":
                return answer.outcome(answer.kind, attempts)
            if answer.payment_id is not None:
                return await self._hold(answer.payment_id, deadline, attempts)
            if time.monotonic() > deadline:
                return answer.outcome("on_hold", attempts)
            # No payment id to read: the same charge replays the stored answer.
            await asyncio.sleep(self.poll_seconds)

    async def _hold(self, payment_id: str, deadline: float, attempts: int) -> ChargeOutcome:
        """Read the payment until it is final; on hold when the wait runs out."""
        while True:
            await asyncio.sleep(self.poll_seconds)
            response = await self.layer.get(f"{SHOP}/payments/{payment_id}", headers=self._headers)
            if response.status_code == 200:
                data = response.json()
                status = data.get("status")
                if status == "charged":
                    return ChargeOutcome(
                        "paid",
                        payment_id,
                        data.get("receipt"),
                        data.get("simulated"),
                        attempts=attempts,
                    )
                if status == "declined":
                    return ChargeOutcome(
                        "declined",
                        payment_id,
                        simulated=data.get("simulated"),
                        decline_reason=data.get("decline_reason"),
                        attempts=attempts,
                    )
            elif 400 <= response.status_code < 500:
                raise StepFailed.from_response("read the payment", response)
            if time.monotonic() > deadline:
                return ChargeOutcome("on_hold", payment_id, attempts=attempts)

    async def read_payment(self, payment_id: str) -> dict[str, Any]:
        """`GET /shop/v1/payments/{payment_id}`."""
        response = await self.layer.get(f"{SHOP}/payments/{payment_id}", headers=self._headers)
        if response.status_code != 200:
            raise StepFailed.from_response("read the payment", response)
        return response.json()

    async def refund(
        self, payment_id: str, amount: int, *, currency: str = "GEL", reason: str | None = None
    ) -> RefundOutcome:
        """`POST /shop/v1/payments/{id}/refunds`; on 202 reads the payment until the refund
        in `refunds[]` is `done` or `failed` (CONTRACTS.md 6.3)."""
        body: dict[str, Any] = {"amount": amount, "currency": currency}
        if reason is not None:
            body["reason"] = reason
        headers = self._headers | {"Idempotency-Key": str(uuid.uuid4())}
        response = await self.layer.post(
            f"{SHOP}/payments/{payment_id}/refunds", json=body, headers=headers
        )
        request_id = response.headers.get("x-request-id")
        data = _json(response) or {}
        if response.status_code == 200:
            return RefundOutcome("done", data.get("refund_id"), data.get("record"))
        if response.status_code != 202:
            return RefundOutcome("failed", error=_error(data), request_id=request_id)
        refund_id = data.get("refund_id")
        deadline = time.monotonic() + self.hold_timeout_seconds
        while time.monotonic() <= deadline:
            await asyncio.sleep(self.poll_seconds)
            payment = await self.read_payment(payment_id)
            for refund in payment.get("refunds", []):
                if refund.get("refund_id") == refund_id and refund.get("status") in {
                    "done",
                    "failed",
                }:
                    return RefundOutcome(refund["status"], refund_id)
        return RefundOutcome("pending", refund_id)

    async def void(self, token: str) -> dict[str, Any]:
        """`POST /shop/v1/tokens/void`."""
        response = await self.layer.post(
            f"{SHOP}/tokens/void", json={"token": token}, headers=self._headers
        )
        if response.status_code != 200:
            raise StepFailed.from_response("void the token", response)
        return response.json()

    async def _receipt_keys(self) -> list[dict[str, Any]]:
        """The keys with `ap2_role: "receipt"` of the layer's `/.well-known/jwks.json`."""
        response = await self.layer.get("/.well-known/jwks.json")
        if response.status_code != 200:
            raise StepFailed.from_response("read the layer's keys", response)
        return [k for k in response.json()["keys"] if k.get("ap2_role") == "receipt"]

    async def verify_refund_record(
        self, record: str, *, refund_id: str, payment_id: str, amount: int
    ) -> receipts.RefundRecord:
        """Verify a refund record (CONTRACTS.md 10.3) under the receipt key: a `Success`
        record of this refund, payment and amount."""
        try:
            claims = receipts.verify_receipt(record, await self._receipt_keys())
        except ValueError as exc:
            raise StepFailed(f"the refund record does not verify: {exc}") from None
        if not isinstance(claims, receipts.RefundRecord) or claims.status != "Success":
            raise StepFailed("the record is not a Success refund record")
        if (claims.jti, claims.payment_id, claims.amount) != (refund_id, payment_id, amount):
            raise StepFailed("the refund record names another refund, payment or amount")
        return claims

    async def verify_receipt(self, receipt: str, *, payment_id: str) -> receipts.PaymentReceipt:
        """Verify a payment receipt under the layer's `/.well-known/jwks.json`, using only
        the key with `ap2_role: "receipt"` (CONTRACTS.md 10.1)."""
        try:
            claims = receipts.verify_receipt(receipt, await self._receipt_keys())
        except ValueError as exc:
            raise StepFailed(f"the receipt does not verify: {exc}") from None
        if not isinstance(claims, receipts.PaymentReceipt) or claims.status != "Success":
            raise StepFailed("the receipt is not a Success payment receipt")
        if claims.payment_id != payment_id:
            raise StepFailed("the receipt names another payment")
        return claims


@dataclass(frozen=True, slots=True)
class _Answer:
    kind: Literal["paid", "declined", "failed", "hold", "retry"]
    data: dict[str, Any]
    request_id: str | None

    @property
    def payment_id(self) -> str | None:
        value = self.data.get("payment_id")
        return value if isinstance(value, str) else None

    def outcome(self, kind: Kind, attempts: int) -> ChargeOutcome:
        return ChargeOutcome(
            kind,
            self.payment_id,
            receipt=self.data.get("receipt"),
            simulated=self.data.get("simulated"),
            decline_reason=self.data.get("decline_reason"),
            error=_error(self.data),
            request_id=self.request_id,
            attempts=attempts,
        )


def _classify(response: httpx2.Response | None) -> _Answer:
    """One answer of `POST /shop/v1/charges` by the table of CONTRACTS.md section 7."""
    if response is None:  # timeout
        return _Answer("hold", {}, None)
    request_id = response.headers.get("x-request-id")
    data = _json(response)
    if data is None:  # unreadable body
        return _Answer("hold", {}, request_id)
    if response.status_code == 200:
        if data.get("status") != "charged":
            raise StepFailed(
                f"the layer answered 200 with status {data.get('status')!r}; "
                "only 200 with charged means paid",
                request_id=request_id,
            )
        return _Answer("paid", data, request_id)
    if response.status_code == 202:
        return _Answer("hold", data, request_id)
    error = _error(data) or {}
    if error.get("side_effects") == "unknown":
        return _Answer("hold", data, request_id)
    if response.status_code == 402 and error.get("code") == "charge_declined":
        return _Answer("declined", data, request_id)
    if error.get("side_effects") == "none" and error.get("retryable") is True:
        return _Answer("retry", data, request_id)
    return _Answer("failed", data, request_id)


def _json(response: httpx2.Response) -> dict[str, Any] | None:
    try:
        body = response.json()
    except ValueError:
        return None
    return body if isinstance(body, dict) else None


def _error(data: dict[str, Any]) -> dict[str, Any] | None:
    error = data.get("error")
    return error if isinstance(error, dict) else None
