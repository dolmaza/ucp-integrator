"""The mock shop's mapping of shop-door answers, one test per answer kind
(CONTRACTS.md sections 6.1, 6.2 and 7), against a tiny fake shop door."""

from collections.abc import Callable
from typing import Any

import httpx2
import pytest

from ap2_mandates import keys, receipts
from mock_client.output import StepFailed
from mock_client.shop import ChargeOutcome, MockShop

pytestmark = pytest.mark.anyio

LAYER = "http://localhost:8090"


async def send(shop: MockShop) -> ChargeOutcome:
    return await shop.charge(
        token="ap2t_x", checkout_hash="h", amount=8000, currency="GEL", order_ref="o-1"
    )


PAID = {"payment_id": "pay_1", "status": "charged", "receipt": "eyJ", "simulated": True}


def error(code: str, *, side_effects: str = "none", retryable: bool = False, **extra: Any) -> Any:
    body = {
        "code": code,
        "rule": None,
        "message": code,
        "fix": f"fix {code}",
        "retryable": retryable,
        "side_effects": side_effects,
        "request_id": "req_1",
        "doc": f"CONTRACTS.md#err-{code}",
    }
    return {**extra, "error": body}


class Door:
    """A fake shop door: charge answers in order, then payment reads in order."""

    def __init__(self, charges: list[Any], reads: list[dict[str, Any]] | None = None) -> None:
        self.charges = charges
        self.reads = reads or []
        self.calls: list[str] = []

    def __call__(self, request: httpx2.Request) -> httpx2.Response:
        assert request.headers["authorization"] == "Bearer shop-key"
        self.calls.append(f"{request.method} {request.url.path}")
        if request.url.path == "/shop/v1/charges":
            answer = self.charges.pop(0)
        else:
            answer = (200, self.reads.pop(0))
        if isinstance(answer, Exception):
            raise answer
        status, body = answer
        if isinstance(body, str):
            return httpx2.Response(status, text=body)
        return httpx2.Response(status, json=body, headers={"x-request-id": "req_1"})


async def charge(door: Door) -> Any:
    async with httpx2.AsyncClient(transport=httpx2.MockTransport(door), base_url=LAYER) as c:
        shop = MockShop("mock-gateway-a.localhost", "shop-key", layer=c, poll_seconds=0)
        return await send(shop)


async def test_200_charged_is_paid() -> None:
    door = Door([(200, PAID)])
    outcome = await charge(door)
    assert (outcome.kind, outcome.payment_id, outcome.receipt) == ("paid", "pay_1", "eyJ")
    assert door.calls == ["POST /shop/v1/charges"]


async def test_200_with_another_status_fails_the_scenario() -> None:
    with pytest.raises(StepFailed, match="only 200 with charged means paid"):
        await charge(Door([(200, {**PAID, "status": "needs_review"})]))


async def test_202_holds_and_reads_the_status_until_final() -> None:
    hold = {
        "status": "needs_review",
        "payment_id": "pay_1",
        "status_url": "/shop/v1/payments/pay_1",
    }
    door = Door([(202, hold)], [{"status": "charging"}, {**PAID}])
    outcome = await charge(door)
    assert outcome.kind == "paid"
    assert door.calls == [
        "POST /shop/v1/charges",
        "GET /shop/v1/payments/pay_1",
        "GET /shop/v1/payments/pay_1",
    ]


async def test_202_then_declined_on_the_status_read() -> None:
    hold = {
        "status": "needs_review",
        "payment_id": "pay_1",
        "status_url": "/shop/v1/payments/pay_1",
    }
    door = Door([(202, hold)], [{"status": "declined", "decline_reason": "bank said no"}])
    outcome = await charge(door)
    assert (outcome.kind, outcome.decline_reason) == ("declined", "bank said no")


async def test_timeout_holds_and_sends_the_same_charge_again() -> None:
    door = Door([httpx2.ReadTimeout("slow"), (200, PAID)])
    outcome = await charge(door)
    assert outcome.kind == "paid"
    assert door.calls == ["POST /shop/v1/charges", "POST /shop/v1/charges"]


async def test_unreadable_body_holds() -> None:
    door = Door([(500, "<html>oops</html>"), (200, PAID)])
    assert (await charge(door)).kind == "paid"


async def test_side_effects_unknown_holds_and_reads_the_payment() -> None:
    busy = error("charge_in_progress", side_effects="unknown", retryable=True, payment_id="pay_1")
    door = Door([(409, busy)], [{**PAID}])
    outcome = await charge(door)
    assert outcome.kind == "paid"
    assert door.calls == ["POST /shop/v1/charges", "GET /shop/v1/payments/pay_1"]


async def test_on_hold_never_becomes_a_failure() -> None:
    hold = {
        "status": "needs_review",
        "payment_id": "pay_1",
        "status_url": "/shop/v1/payments/pay_1",
    }
    reads = [{"status": "needs_review"}] * 1000
    async with httpx2.AsyncClient(
        transport=httpx2.MockTransport(Door([(202, hold)], reads)), base_url=LAYER
    ) as c:
        shop = MockShop(
            "mock-gateway-a.localhost",
            "shop-key",
            layer=c,
            poll_seconds=0,
            hold_timeout_seconds=0.05,
        )
        outcome = await send(shop)
    assert outcome.kind == "on_hold"
    assert "on hold" in outcome.failure("charge").message


async def test_402_is_a_decline() -> None:
    declined = error("charge_declined", payment_id="pay_1", decline_reason="card_replaced")
    outcome = await charge(Door([(402, declined)]))
    assert (outcome.kind, outcome.decline_reason) == ("declined", "card_replaced")


async def test_retryable_without_side_effects_is_sent_once_more() -> None:
    unavailable = error("psp_unavailable", retryable=True)
    door = Door([(502, unavailable), (200, PAID)])
    assert (await charge(door)).kind == "paid"
    assert len(door.calls) == 2


async def test_a_second_retryable_error_is_a_failure() -> None:
    busy = error("busy", retryable=True)
    door = Door([(503, busy), (503, busy)])
    outcome = await charge(door)
    assert outcome.kind == "failed"
    assert len(door.calls) == 2
    failure = outcome.failure("charge")
    assert (failure.code, failure.fix, failure.request_id) == ("busy", "fix busy", "req_1")


async def test_any_other_error_is_a_failure() -> None:
    outcome = await charge(Door([(409, error("token_released"))]))
    assert outcome.kind == "failed"
    assert outcome.error is not None and outcome.error["code"] == "token_released"


def jwks_door(receipt_key: dict[str, str], consent: dict[str, str]) -> Callable[..., Any]:
    def door(request: httpx2.Request) -> httpx2.Response:
        assert request.url.path == "/.well-known/jwks.json"
        return httpx2.Response(
            200,
            json={
                "keys": [
                    keys.public_jwk(consent, with_kid=True) | {"ap2_role": "consent"},
                    keys.public_jwk(receipt_key, with_kid=True) | {"ap2_role": "receipt"},
                ]
            },
        )

    return door


def receipt_claims() -> receipts.PaymentReceipt:
    return receipts.PaymentReceipt(
        status="Success",
        iss=LAYER,
        iat=1,
        reference="r",
        payment_id="pay_1",
        jti="pay_1",
        transaction_id="h",
        amount=8000,
        currency="GEL",
        payee_id="mock-gateway-a.localhost",
        simulated=True,
    )


async def test_receipt_verifies_only_under_the_receipt_key() -> None:
    receipt_key, consent = keys.generate_es256(), keys.generate_es256()
    good = receipts.sign_receipt(receipt_claims(), receipt_key=receipt_key)
    forged = receipts.sign_receipt(receipt_claims(), receipt_key=consent)
    transport = httpx2.MockTransport(jwks_door(receipt_key, consent))
    async with httpx2.AsyncClient(transport=transport, base_url=LAYER) as c:
        shop = MockShop("mock-gateway-a.localhost", "k", layer=c)
        claims = await shop.verify_receipt(good, payment_id="pay_1")
        assert claims.amount == 8000
        with pytest.raises(StepFailed, match="does not verify"):
            await shop.verify_receipt(forged, payment_id="pay_1")
        with pytest.raises(StepFailed, match="another payment"):
            await shop.verify_receipt(good, payment_id="pay_2")
