"""The mock agent: the chains it closes verify, and every agent request is signed."""

import json
import time
from typing import Any

import httpx2
import pytest

from ap2_mandates import checkout_jwt, httpsig, keys, mandates, verify
from ap2_mandates.constraints import (
    AllowedMerchants,
    AllowedPayees,
    AmountRange,
    Merchant,
    Payee,
    PaymentInstrument,
)
from mock_client.agent import Limits, MockAgent, Shop
from mock_client.gateway import build_checkout
from mock_client.settings import SHOP_A

pytestmark = pytest.mark.anyio

ISSUER = "http://localhost:8090"
GATEWAY = "http://mock-gateway-a.localhost:8091"
SHOP = Shop(SHOP_A, "Shop A", GATEWAY, GATEWAY)
LINES = [{"id": "tea-01", "title": "Tea", "price": 4000, "quantity": 2}]


def limits_for(agent_key: dict[str, str], consent: dict[str, str], now: int) -> Limits:
    pair = mandates.issue_open_pair(
        checkout_constraints=[AllowedMerchants(allowed=[Merchant(id=SHOP_A, name="Shop A")])],
        payment_constraints=[
            AmountRange(currency="GEL", max=10000),
            AllowedPayees(allowed=[Payee(id=SHOP_A, name="Shop A", website=GATEWAY)]),
        ],
        agent_jwk=keys.public_jwk(agent_key),
        consent_key=consent,
        now=now,
        valid_days=7,
    )
    return Limits(
        "lp_1",
        "ms_1",
        pair.open_checkout,
        pair.open_payment,
        PaymentInstrument(id="card_1", type="card", description="Visa 4242"),
        ISSUER,
    )


async def test_closed_chains_verify() -> None:
    now = int(time.time())
    consent, agent_key = keys.generate_es256(), keys.generate_es256()
    root_keys = {keys.kid_of(consent): keys.public_jwk(consent)}
    checkout = build_checkout(SHOP_A, GATEWAY, LINES, keys.generate_es256())
    async with httpx2.AsyncClient() as unused:
        agent = MockAgent(agent_key, layer=unused, gateway=unused, clock=lambda: now)
        purchase = agent.close(limits_for(agent_key, consent, now), SHOP, checkout)

    assert purchase.amount == 8000
    assert purchase.transaction_id == checkout_jwt.checkout_hash(purchase.checkout_jwt)

    paid = verify.verify_chain(
        purchase.payment_chain,
        root_keys=root_keys,
        own_root_kids={keys.kid_of(consent)},
        kind="payment",
        expected_aud=ISSUER,
        expected_nonce=purchase.transaction_id,
        now=now,
    )
    assert paid.agent_kid == keys.kid_of(agent_key)
    assert paid.closed_content.payee.id == SHOP_A
    assert paid.closed_content.payment_amount.amount == 8000
    assert paid.closed_content.payment_instrument.id == "card_1"

    checked = verify.verify_chain(
        purchase.checkout_chain,
        root_keys=root_keys,
        own_root_kids={keys.kid_of(consent)},
        kind="checkout",
        expected_aud=GATEWAY,
        expected_nonce=None,
        now=now,
    )
    assert checked.closed_content.checkout_hash == purchase.transaction_id
    assert checked.closed_content.checkout_jwt == purchase.checkout_jwt


ANSWERS: dict[tuple[str, str], tuple[int, dict[str, Any]]] = {
    ("GET", "/agent/v1/shops"): (200, {"shops": []}),
    ("POST", "/agent/v1/limits/proposals"): (
        201,
        {
            "proposal_id": "lp_1",
            "status": "proposed",
            "confirm_url": f"{ISSUER}/limits/lp_1",
            "expires_at": "2099-01-01T00:00:00Z",
            "issuer": ISSUER,
        },
    ),
    ("GET", "/agent/v1/limits/proposals/lp_1"): (200, {"status": "proposed", "issuer": ISSUER}),
    ("POST", "/agent/v1/payment-requests"): (
        201,
        {"payment_request_id": "pr_1", "status": "allowed", "token": "ap2t_x"},
    ),
    ("GET", "/agent/v1/payment-requests/pr_1"): (200, {"status": "allowed"}),
    ("POST", "/agent/v1/payment-requests/pr_1/release"): (200, {"token_state": "released"}),
}


async def test_every_agent_request_is_signed_over_the_required_components() -> None:
    now = int(time.time())
    consent, agent_key = keys.generate_es256(), keys.generate_es256()
    public = keys.public_jwk(agent_key)
    seen: list[tuple[str, str, tuple[str, ...]]] = []

    def door(request: httpx2.Request) -> httpx2.Response:
        body = request.content
        result = httpsig.verify_request(
            request.method,
            str(request.url),
            request.headers,
            body,
            lambda kid: public if kid == keys.kid_of(public) else None,
        )
        assert "alg=" not in request.headers["signature-input"]
        if body:
            assert request.headers["content-type"] == "application/json"
            json.loads(body)
        seen.append((request.method, request.url.path, result.covered_components))
        status, answer = ANSWERS[(request.method, request.url.path)]
        return httpx2.Response(status, json=answer)

    async with httpx2.AsyncClient(transport=httpx2.MockTransport(door), base_url=ISSUER) as layer:
        agent = MockAgent(agent_key, layer=layer, gateway=layer, clock=lambda: now)
        checkout = build_checkout(SHOP_A, GATEWAY, LINES, keys.generate_es256())
        purchase = agent.close(limits_for(agent_key, consent, now), SHOP, checkout)
        await agent.list_shops()
        await agent.propose(amount_max=10000, budget_max=20000, shop_ids=[SHOP_A])
        await agent.read_proposal("lp_1")
        await agent.request_payment(purchase)
        await agent.read_payment_request("pr_1")
        await agent.release("pr_1")

    assert len(seen) == len(ANSWERS)
    for method, _, covered in seen:
        base = ["@method", "@authority", "@path"]
        if method == "POST":
            assert list(covered) == [*base, "content-type", "content-digest", "idempotency-key"]
        else:
            assert list(covered) == base
