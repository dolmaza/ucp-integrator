"""The limits page, /limits/{proposal_id} (part 03, 9.7; D2 row 22; D3 rows 30 to 32)."""

import json
import uuid
from collections.abc import Awaitable, Callable
from typing import Any

import httpx2
import pytest
from sqlalchemy import func, select

from ap2_mandates import keys, verify
from ap2_mandates.constraints import (
    AllowedMerchants,
    AllowedPayees,
    AmountRange,
    Budget,
    LineItems,
    Reference,
)
from ap2_mandates.keys import Jwk
from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db.schema import audit_log, mandate_sets
from flitt_ap2_layer.registry import shop_registry
from flitt_ap2_layer.services import cards, limits

pytestmark = pytest.mark.anyio

SHOP_A = "mock-gateway-a.localhost"
SignIn = Callable[..., Awaitable[str]]


@pytest.fixture
def agent_key() -> Jwk:
    return keys.generate_es256()


@pytest.fixture
def propose(ctx: AppContext, agent_key: Jwk) -> Callable[..., Awaitable[str]]:
    """Create a proposal through the service, as the agent door does; returns its id."""

    async def run(**overrides: Any) -> str:
        body: dict[str, Any] = {
            "agent_jwk": keys.public_jwk(agent_key),
            "kind": "general",
            "currency": "GEL",
            "amount_max": 10000,
            "budget_max": 20000,
            "shop_ids": [SHOP_A],
            "note": "Weekly groceries",
        } | overrides
        body = {k: v for k, v in body.items() if v is not None}
        proposal = limits.parse_proposal(json.dumps(body).encode(), shop_registry(ctx))
        answer = await limits.create_proposal(
            ctx,
            proposal,
            agent_kid=keys.kid_of(agent_key),
            key=str(uuid.uuid4()),
            digest=uuid.uuid4().hex,
        )
        return str(answer.body["proposal_id"])

    return run


async def count_sets(ctx: AppContext) -> int:
    async with ctx.engines.read.connect() as conn:
        return int(
            (await conn.execute(select(func.count()).select_from(mandate_sets))).scalar_one()
        )


async def decide(
    client: httpx2.AsyncClient, proposal_id: str, decision: str, csrf: str
) -> httpx2.Response:
    return await client.post(
        f"/limits/{proposal_id}", data={"decision": decision, "csrf_token": csrf}
    )


async def test_without_session_get_redirects_to_login(
    client: httpx2.AsyncClient, propose: Callable[..., Awaitable[str]]
) -> None:
    proposal_id = await propose()
    response = await client.get(f"/limits/{proposal_id}")
    assert response.status_code == 303
    assert response.headers["location"] == f"/login?next=%2Flimits%2F{proposal_id}"


async def test_without_session_post_is_the_sign_in_page(
    client: httpx2.AsyncClient, propose: Callable[..., Awaitable[str]], ctx: AppContext
) -> None:
    proposal_id = await propose()
    response = await decide(client, proposal_id, "allow", "x")
    assert response.status_code == 401
    assert "Sign in again" in response.text
    assert await count_sets(ctx) == 0


async def test_post_without_csrf_is_refused(
    client: httpx2.AsyncClient,
    sign_in: SignIn,
    propose: Callable[..., Awaitable[str]],
    ctx: AppContext,
) -> None:
    await cards.start_save(ctx)
    proposal_id = await propose()
    await sign_in(client)
    response = await decide(client, proposal_id, "allow", "wrong")
    assert response.status_code == 403
    assert await count_sets(ctx) == 0


async def test_proposed_page_in_plain_sentences(
    client: httpx2.AsyncClient,
    sign_in: SignIn,
    propose: Callable[..., Awaitable[str]],
    ctx: AppContext,
    agent_key: Jwk,
) -> None:
    await cards.start_save(ctx)
    proposal_id = await propose(note="<script>alert(1)</script>‮ok", amount_min=500)
    await sign_in(client)
    page = (await client.get(f"/limits/{proposal_id}")).text
    kid = keys.kid_of(agent_key)
    assert f"Allow agent key {kid[:8]}… to spend up to 100.00 GEL per purchase" in page
    assert "and 200.00 GEL in total at Shop A until 13 Dec 2026, 14:15, without asking you." in page
    assert "Check that your agent shows the same code in the chat" in page
    assert f"<code>{kid[:8]}</code>" in page
    assert "At least 5.00 GEL per purchase" in page
    assert "This adds to your existing limits. You cannot undo it here." in page
    assert "Text from the agent, not verified" in page
    assert "<script>" not in page and "&lt;script&gt;" in page
    assert "‮" not in page
    assert 'value="allow">Allow these limits' in page
    assert "Refuse" in page


async def test_page_without_budget_and_with_items(
    client: httpx2.AsyncClient,
    sign_in: SignIn,
    propose: Callable[..., Awaitable[str]],
    ctx: AppContext,
) -> None:
    await cards.start_save(ctx)
    item = {"id": "l1", "acceptable_items": [{"id": "m", "title": "Milk 1 l"}], "quantity": 2}
    proposal_id = await propose(budget_max=None, kind="buy_order", line_items=[item])
    await sign_in(client)
    page = (await client.get(f"/limits/{proposal_id}")).text
    assert "per purchase, with no total limit, at Shop A" in page
    assert "2 &times; Milk 1 l" in page


async def test_no_card_disables_allow_and_redirects_to_card(
    client: httpx2.AsyncClient,
    sign_in: SignIn,
    propose: Callable[..., Awaitable[str]],
    ctx: AppContext,
) -> None:
    proposal_id = await propose()
    csrf = await sign_in(client)
    page = (await client.get(f"/limits/{proposal_id}")).text
    assert "Save a card first" in page
    assert f'href="/card?next=%2Flimits%2F{proposal_id}"' in page
    assert 'value="allow" disabled>' in page
    response = await decide(client, proposal_id, "allow", csrf)
    assert response.status_code == 303
    assert response.headers["location"] == f"/card?next=%2Flimits%2F{proposal_id}"
    assert await count_sets(ctx) == 0
    async with ctx.engines.read.connect() as conn:
        proposal = await limits.get_proposal(conn, proposal_id)
    assert proposal is not None and proposal.state == "proposed"


async def test_yes_signs_the_open_pair(
    client: httpx2.AsyncClient,
    sign_in: SignIn,
    propose: Callable[..., Awaitable[str]],
    ctx: AppContext,
    agent_key: Jwk,
) -> None:
    await cards.start_save(ctx)
    item = {"id": "l1", "acceptable_items": [{"id": "m", "title": "Milk"}], "quantity": 2}
    proposal_id = await propose(kind="buy_order", line_items=[item], amount_min=100, valid_days=3)
    csrf = await sign_in(client)
    response = await decide(client, proposal_id, "allow", csrf)
    assert response.status_code == 303
    assert response.headers["location"] == "/"
    landing = await client.get("/card")
    assert "Limits active. Return to your chat." in landing.text

    async with ctx.engines.read.connect() as conn:
        proposal = await limits.get_proposal(conn, proposal_id)
        assert proposal is not None and proposal.mandate_set_id is not None
        mset = await limits.get_mandate_set(conn, proposal.mandate_set_id)
        actions = (await conn.execute(select(audit_log.c.action))).scalars().all()
    assert proposal.state == "confirmed"
    assert mset is not None and mset.state == "active" and mset.budget_max == 20000
    assert mset.exp == ctx.clock() + 3 * 86400
    assert "limits_confirmed" in actions

    root_keys = {ctx.keys.consent_kid: keys.public_jwk(ctx.keys.consent)}
    own = {ctx.keys.consent_kid}
    payment = verify.verify_root(
        mset.open_payment, root_keys=root_keys, own_root_kids=own, kind="payment"
    )
    checkout = verify.verify_root(
        mset.open_checkout, root_keys=root_keys, own_root_kids=own, kind="checkout"
    )
    for root in (payment, checkout):
        content = root.open_model.model_validate(root.contents[0])
        assert content.cnf.jwk == keys.public_jwk(agent_key)
    assert payment.root_jwt_digest == mset.open_payment_jwt_digest

    shop = {"id": SHOP_A, "name": "Shop A", "website": "http://mock-gateway-a.localhost:8091"}
    payment_constraints = payment.open_model.model_validate(payment.contents[0]).constraints
    by_type = {c.type: c for c in payment_constraints}
    assert by_type["payment.amount_range"] == AmountRange(currency="GEL", max=10000, min=100)
    assert by_type["payment.budget"] == Budget(max=20000, currency="GEL")
    allowed = by_type["payment.allowed_payees"]
    assert isinstance(allowed, AllowedPayees)
    assert [p.model_dump() for p in allowed.allowed] == [shop]
    reference = by_type["payment.reference"]
    assert isinstance(reference, Reference)
    assert reference.conditional_transaction_id == mset.open_checkout_digest
    assert len(payment_constraints) == 4

    checkout_constraints = checkout.open_model.model_validate(checkout.contents[0]).constraints
    merchants, line_items = checkout_constraints
    assert isinstance(merchants, AllowedMerchants)
    assert [m.model_dump() for m in merchants.allowed] == [shop]
    assert isinstance(line_items, LineItems)
    assert line_items.items[0].quantity == 2
    assert line_items.items[0].acceptable_items[0].title == "Milk"


async def test_second_yes_changes_nothing(
    client: httpx2.AsyncClient,
    sign_in: SignIn,
    propose: Callable[..., Awaitable[str]],
    ctx: AppContext,
) -> None:
    await cards.start_save(ctx)
    proposal_id = await propose()
    csrf = await sign_in(client)
    await decide(client, proposal_id, "allow", csrf)
    again = await decide(client, proposal_id, "allow", csrf)
    assert again.headers["location"] == f"/limits/{proposal_id}"
    assert await count_sets(ctx) == 1
    page = (await client.get(again.headers["location"])).text
    assert "already allowed" in page
    assert 'id="limits-confirmed"' in page
    refused = await decide(client, proposal_id, "refuse", csrf)
    assert refused.headers["location"] == f"/limits/{proposal_id}"
    async with ctx.engines.read.connect() as conn:
        proposal = await limits.get_proposal(conn, proposal_id)
    assert proposal is not None and proposal.state == "confirmed"


async def test_no_refuses(
    client: httpx2.AsyncClient,
    sign_in: SignIn,
    propose: Callable[..., Awaitable[str]],
    ctx: AppContext,
) -> None:
    await cards.start_save(ctx)
    proposal_id = await propose()
    csrf = await sign_in(client)
    response = await decide(client, proposal_id, "refuse", csrf)
    assert response.status_code == 303 and response.headers["location"] == "/"
    page = (await client.get(f"/limits/{proposal_id}")).text
    assert "Limits refused." in page
    assert 'id="limits-refused"' in page
    after = await decide(client, proposal_id, "allow", csrf)
    assert after.headers["location"] == f"/limits/{proposal_id}"
    assert await count_sets(ctx) == 0


async def test_expired_changes_nothing(
    client: httpx2.AsyncClient,
    sign_in: SignIn,
    propose: Callable[..., Awaitable[str]],
    ctx: AppContext,
    clock: Any,
) -> None:
    await cards.start_save(ctx)
    proposal_id = await propose()
    csrf = await sign_in(client)
    clock.advance(1800)
    page = (await client.get(f"/limits/{proposal_id}")).text
    assert 'id="limits-expired"' in page
    assert "Allow these limits" not in page
    response = await decide(client, proposal_id, "allow", csrf)
    assert response.headers["location"] == f"/limits/{proposal_id}"
    assert await count_sets(ctx) == 0
    landing = (await client.get(f"/limits/{proposal_id}")).text
    assert "This request has expired" in landing


async def test_unknown_proposal_is_not_found(client: httpx2.AsyncClient, sign_in: SignIn) -> None:
    await sign_in(client)
    response = await client.get("/limits/lp_missing")
    assert response.status_code == 404
