"""Limit proposals on the agent door (part 03, 2.3 and 2.4; CONTRACTS.md 3.2 and 3.3)."""

import json
import uuid
from collections.abc import Awaitable, Callable
from typing import Any

import httpx2
import pytest
from sqlalchemy import func, select

from ap2_mandates import keys, mandates, verify
from ap2_mandates.checkout_jwt import checkout_hash
from ap2_mandates.constraints import Payee, PaymentAmount, PaymentInstrument
from ap2_mandates.keys import Jwk
from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db.schema import idempotency, mandate_sets, proposals
from flitt_ap2_layer.services import limits

pytestmark = pytest.mark.anyio

PROPOSALS = "/agent/v1/limits/proposals"
SHOP_A = "mock-gateway-a.localhost"

type Body = Callable[..., dict[str, Any]]


async def post(
    client: httpx2.AsyncClient, body: dict[str, Any], key: str | None = None
) -> httpx2.Response:
    return await client.post(
        PROPOSALS, json=body, headers={"Idempotency-Key": key or str(uuid.uuid4())}
    )


def error_of(response: httpx2.Response) -> tuple[int, str, str | None]:
    error = response.json()["error"]
    return response.status_code, error["code"], error["rule"]


async def count(ctx: AppContext, table: Any) -> int:
    async with ctx.engines.read.connect() as conn:
        return int((await conn.execute(select(func.count()).select_from(table))).scalar_one())


async def test_proposal_answer_shape(
    agent_client: httpx2.AsyncClient, proposal_body: Body, ctx: AppContext
) -> None:
    response = await post(agent_client, proposal_body())
    assert response.status_code == 201, response.text
    data = response.json()
    assert set(data) == {"proposal_id", "status", "confirm_url", "expires_at", "issuer"}
    assert data["proposal_id"].startswith("lp_")
    assert data["status"] == "proposed"
    assert data["confirm_url"] == f"http://localhost:8090/limits/{data['proposal_id']}"
    assert data["expires_at"] == "2026-12-06T10:45:00Z"  # clock + 1800 s
    assert data["issuer"] == ctx.settings.ap2_issuer == "http://localhost:8090"


@pytest.mark.parametrize(
    ("overrides", "rule"),
    [
        ({"currency": "USD"}, "currency"),
        ({"amount_max": 0}, "amount_max"),
        ({"amount_max": 10**12 + 1}, "amount_max"),
        ({"amount_max": "100"}, "amount_max"),
        ({"amount_max": 10.5}, "amount_max"),
        ({"amount_min": 20000}, "amount_min"),
        ({"amount_min": 0}, "amount_min"),
        ({"budget_max": 0}, "budget_max"),
        ({"budget_max": True}, "budget_max"),
        ({"shop_ids": []}, "shop_ids"),
        ({"shop_ids": ["unknown.localhost"]}, "shop_ids"),
        (
            {
                "line_items": [
                    {"id": "l1", "acceptable_items": [{"id": "a", "title": "A"}], "quantity": 1}
                ]
            },
            "line_items",
        ),
        ({"valid_days": 0}, "valid_days"),
        ({"valid_days": 31}, "valid_days"),
        ({"note": "x" * 201}, "note"),
    ],
)
async def test_limits_invalid_names_the_field(
    agent_client: httpx2.AsyncClient, proposal_body: Body, overrides: dict[str, Any], rule: str
) -> None:
    response = await post(agent_client, proposal_body(**overrides))
    assert error_of(response) == (400, "limits_invalid", rule)


async def test_bad_line_item_on_a_buy_order(
    agent_client: httpx2.AsyncClient, proposal_body: Body
) -> None:
    item = {"id": "l1", "acceptable_items": [], "quantity": 1}
    response = await post(agent_client, proposal_body(kind="buy_order", line_items=[item]))
    assert error_of(response) == (400, "limits_invalid", "line_items")


async def test_private_agent_jwk_is_refused(
    agent_client: httpx2.AsyncClient, proposal_body: Body, agent_key: Jwk
) -> None:
    response = await post(agent_client, proposal_body(agent_jwk=dict(agent_key)))
    assert error_of(response) == (400, "limits_invalid", "agent_jwk")


async def test_agent_jwk_is_rebuilt_from_public_members(
    agent_client: httpx2.AsyncClient, proposal_body: Body, agent_key: Jwk, ctx: AppContext
) -> None:
    jwk = {**keys.public_jwk(agent_key), "kid": "mine", "use": "sig"}
    response = await post(agent_client, proposal_body(agent_jwk=jwk))
    assert response.status_code == 201
    async with ctx.engines.read.connect() as conn:
        stored = (await conn.execute(select(proposals.c.agent_jwk))).scalar_one()
    assert json.loads(stored) == keys.public_jwk(agent_key)


@pytest.mark.parametrize(
    ("overrides", "rule"),
    [
        ({"kind": "other"}, "kind"),
        ({"amount_max": None}, "amount_max"),
        ({"shop_ids": "x"}, "shop_ids"),
    ],
)
async def test_wrong_shape_is_request_invalid(
    agent_client: httpx2.AsyncClient, proposal_body: Body, overrides: dict[str, Any], rule: str
) -> None:
    response = await post(agent_client, proposal_body(**overrides))
    assert error_of(response) == (422, "request_invalid", rule)


async def test_missing_idempotency_key(
    agent_client: httpx2.AsyncClient, proposal_body: Body
) -> None:
    response = await agent_client.post(PROPOSALS, json=proposal_body())
    assert error_of(response) == (422, "idempotency_key_missing", None)


async def test_defaults_and_stripped_text(
    agent_client: httpx2.AsyncClient, proposal_body: Body, ctx: AppContext
) -> None:
    title = "Milk‮\u0007 " + "y" * 100
    item = {"id": "l1", "acceptable_items": [{"id": "milk", "title": title}], "quantity": 2}
    body = proposal_body(
        kind="buy_order",
        line_items=[item],
        valid_days=None,
        budget_max=None,
        note="Hi‮there\u0000",
    )
    response = await post(agent_client, body)
    assert response.status_code == 201, response.text
    async with ctx.engines.read.connect() as conn:
        proposal = await limits.get_proposal(conn, response.json()["proposal_id"])
    assert proposal is not None
    assert proposal.note == "Hithere"
    assert proposal.limits.valid_days == 7
    assert proposal.limits.budget_max is None
    stored_title = proposal.limits.line_items[0].acceptable_items[0][1]
    assert stored_title.startswith("Milk ") and len(stored_title) == 80


async def test_same_key_and_body_replays(
    agent_client: httpx2.AsyncClient, proposal_body: Body, ctx: AppContext
) -> None:
    key = str(uuid.uuid4())
    first = await post(agent_client, proposal_body(), key)
    second = await post(agent_client, proposal_body(), key)
    assert first.status_code == second.status_code == 201
    assert first.json() == second.json()
    assert await count(ctx, proposals) == 1
    assert await count(ctx, idempotency) == 1


async def test_same_key_other_body_is_refused(
    agent_client: httpx2.AsyncClient, proposal_body: Body, ctx: AppContext
) -> None:
    key = str(uuid.uuid4())
    await post(agent_client, proposal_body(), key)
    response = await post(agent_client, proposal_body(amount_max=5000), key)
    assert error_of(response) == (422, "idempotency_key_reused", None)
    assert await count(ctx, proposals) == 1


async def test_same_key_from_another_agent_is_its_own(
    agent_client: httpx2.AsyncClient,
    make_agent_client: Callable[[Jwk | None], httpx2.AsyncClient],
    proposal_body: Body,
    other_agent_key: Jwk,
) -> None:
    key = str(uuid.uuid4())
    await post(agent_client, proposal_body(), key)
    other = make_agent_client(other_agent_key)
    response = await post(other, proposal_body(agent_jwk=keys.public_jwk(other_agent_key)), key)
    assert response.status_code == 201


async def test_another_agents_proposal_is_not_found(
    agent_client: httpx2.AsyncClient,
    make_agent_client: Callable[[Jwk | None], httpx2.AsyncClient],
    proposal_body: Body,
    other_agent_key: Jwk,
) -> None:
    mine = await post(agent_client, proposal_body())
    other = make_agent_client(other_agent_key)
    await post(other, proposal_body(agent_jwk=keys.public_jwk(other_agent_key)))
    response = await other.get(f"{PROPOSALS}/{mine.json()['proposal_id']}")
    assert error_of(response) == (404, "not_found", None)
    missing = await agent_client.get(f"{PROPOSALS}/lp_missing")
    assert error_of(missing) == (404, "not_found", None)


async def test_unconfirmed_proposal_expires(
    agent_client: httpx2.AsyncClient, proposal_body: Body, ctx: AppContext, clock: Any
) -> None:
    created = await post(agent_client, proposal_body())
    proposal_id = created.json()["proposal_id"]
    read = await agent_client.get(f"{PROPOSALS}/{proposal_id}")
    assert read.json() == {"status": "proposed", "issuer": "http://localhost:8090"}
    clock.advance(1800)
    read = await agent_client.get(f"{PROPOSALS}/{proposal_id}")
    assert read.json()["status"] == "expired"
    assert await limits.confirm(ctx, proposal_id) == "expired"
    assert await count(ctx, mandate_sets) == 0


async def test_confirmed_read_carries_what_the_agent_needs(
    make_confirmed_set: Callable[..., Awaitable[Any]], agent_client: httpx2.AsyncClient
) -> None:
    confirmed = await make_confirmed_set()
    read = await agent_client.get(f"{PROPOSALS}/{confirmed.proposal_id}")
    data = read.json()
    assert set(data) == {"status", "mandate_set_id", "mandates", "instrument", "issuer"}
    assert data["status"] == "confirmed"
    assert data["mandate_set_id"].startswith("ms_")
    assert data["instrument"]["id"] == confirmed.card_id
    assert data["instrument"]["type"] == "card"


async def test_confirmed_mandates_close_and_verify(
    make_confirmed_set: Callable[..., Awaitable[Any]], ctx: AppContext
) -> None:
    confirmed = await make_confirmed_set()
    now = ctx.clock()
    transaction_id = checkout_hash("eyJhbGciOiJFUzI1NiJ9.eyJ0b3RhbCI6ODAwMH0.c2ln")
    chain = mandates.close_payment(
        confirmed.payment,
        agent_key=confirmed.agent_key,
        transaction_id=transaction_id,
        payee=Payee(id=SHOP_A, name="Shop A", website="http://mock-gateway-a.localhost:8091"),
        payment_amount=PaymentAmount(amount=8000, currency="GEL"),
        payment_instrument=PaymentInstrument(**confirmed.instrument),
        aud=confirmed.issuer,
        now=now,
    )
    consent_kid = ctx.keys.consent_kid
    result = verify.verify_chain(
        chain,
        root_keys={consent_kid: keys.public_jwk(ctx.keys.consent)},
        own_root_kids={consent_kid},
        kind="payment",
        expected_aud=confirmed.issuer,
        expected_nonce=transaction_id,
        now=now,
    )
    assert result.agent_kid == keys.kid_of(confirmed.agent_key)
    assert result.closed_content.payment_amount.amount == 8000
    async with ctx.engines.read.connect() as conn:
        found = await limits.mandate_set_by_open_payment_jwt_digest(conn, result.root_jwt_digest)
    assert found is not None and found.id == confirmed.mandate_set_id
