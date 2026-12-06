"""`POST /agent/v1/payment-requests`, its GET and its release (part 02 sections 3 to 5 and
9; part 03 2.5 to 2.7; CONTRACTS.md 3.4 to 3.6).

The gateway profile is served by a `MockTransport` on the app's shared client. After
every test the ledger invariant holds: `reserved` equals the sum of `issued` tokens (plus
`charging` and `needs_review` payments, none here) and `spent` is 0.
"""

import hashlib
import json
import re
import sys
import uuid
from collections.abc import AsyncIterator, Awaitable, Callable
from dataclasses import dataclass
from pathlib import Path
from typing import Any

import httpx2
import pytest
from fastapi import FastAPI
from sqlalchemy import func, select, update

from ap2_mandates import keys, receipts
from ap2_mandates.checkout_jwt import checkout_hash
from ap2_mandates.constraints import PaymentAmount, PaymentInstrument
from ap2_mandates.keys import Jwk
from ap2_mandates.mandates import close_payment
from flitt_ap2_layer.api import rfc3339
from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db.schema import (
    audit_log,
    cards,
    mandate_sets,
    payment_requests,
    payment_tokens,
    payments,
)
from flitt_ap2_layer.services import limits
from flitt_ap2_layer.services import payment_requests as service

sys.path.insert(0, str(Path(__file__).parents[1]))
import checks_support as cs  # noqa: E402

pytestmark = pytest.mark.anyio

START = 1_796_552_100
PATH = "/agent/v1/payment-requests"
GATEWAY_KEY = cs.KEYS.gateways[cs.SHOP_A.id]
TOKEN_RE = re.compile(r"^ap2t_[A-Za-z0-9_-]{43}$")

type Body = Callable[..., dict[str, Any]]


# Gateway and app.


@dataclass
class Gateway:
    up: bool = True


@pytest.fixture
def gateway() -> Gateway:
    return Gateway()


@pytest.fixture
async def app(make_app: Callable[..., Any], gateway: Gateway) -> FastAPI:
    def profile(request: httpx2.Request) -> httpx2.Response:
        if not gateway.up:
            raise httpx2.ConnectError("connection refused", request=request)
        return httpx2.Response(200, json={"keys": cs.KEYS.profile_keys(cs.SHOP_A.id)})

    return await make_app(transport=httpx2.MockTransport(profile))


# Ledger invariant after every test.


async def assert_ledger(ctx: AppContext) -> None:
    async with ctx.engines.read.connect() as conn:
        sets = (await conn.execute(select(mandate_sets))).all()
        for row in sets:
            held = (
                await conn.execute(
                    select(func.coalesce(func.sum(payment_tokens.c.amount), 0))
                    .join(
                        payment_requests,
                        payment_requests.c.id == payment_tokens.c.payment_request_id,
                    )
                    .where(payment_requests.c.mandate_set_id == row.id)
                    .where(payment_tokens.c.state == "issued")
                )
            ).scalar_one()
            charging = (
                await conn.execute(
                    select(func.coalesce(func.sum(payments.c.amount), 0))
                    .where(payments.c.mandate_set_id == row.id)
                    .where(payments.c.state.in_(("charging", "needs_review")))
                )
            ).scalar_one()
            assert row.reserved == held + charging, (row.reserved, held, charging)
            assert row.spent == 0


@pytest.fixture(autouse=True)
async def ledger_invariant(ctx: AppContext) -> AsyncIterator[None]:
    yield
    await assert_ledger(ctx)


# Builders.


@dataclass(frozen=True)
class Purchase:
    body: dict[str, Any]
    checkout_jwt: str
    chain: str


def purchase(
    conf: Any,
    *,
    amount: int = 2500,
    checkout_id: str = "chk_1",
    agent_key: Jwk | None = None,
    card_id: str | None = None,
    now: int = START,
    checkout_jwt: str | None = None,
) -> Purchase:
    jwt = checkout_jwt or cs.sign_checkout(
        cs.make_checkout(amount=amount, checkout_id=checkout_id), GATEWAY_KEY
    )
    chain = close_payment(
        conf.payment,
        agent_key=agent_key or conf.agent_key,
        transaction_id=checkout_hash(jwt),
        payee=cs.payee_of(cs.SHOP_A),
        payment_amount=PaymentAmount(amount=amount, currency="GEL"),
        payment_instrument=PaymentInstrument(id=card_id or conf.card_id, type="card"),
        aud=conf.issuer,
        now=now,
    )
    return Purchase({"payment_mandate": chain, "checkout_jwt": jwt}, jwt, chain)


async def post(
    client: httpx2.AsyncClient, body: dict[str, Any] | bytes, key: str | None = None
) -> httpx2.Response:
    content = body if isinstance(body, bytes) else json.dumps(body).encode()
    return await client.post(
        PATH,
        content=content,
        headers={"Idempotency-Key": key or str(uuid.uuid4()), "Content-Type": "application/json"},
    )


async def release(
    client: httpx2.AsyncClient, pr_id: str, key: str | None = None, reason: str = "abandoned"
) -> httpx2.Response:
    return await client.post(
        f"{PATH}/{pr_id}/release",
        json={"reason": reason},
        headers={"Idempotency-Key": key or str(uuid.uuid4())},
    )


async def request_row(ctx: AppContext, pr_id: str) -> Any:
    async with ctx.engines.read.connect() as conn:
        return (
            await conn.execute(select(payment_requests).where(payment_requests.c.id == pr_id))
        ).one()


async def token_row(ctx: AppContext, pr_id: str) -> Any:
    async with ctx.engines.read.connect() as conn:
        return (
            await conn.execute(
                select(payment_tokens).where(payment_tokens.c.payment_request_id == pr_id)
            )
        ).first()


async def count(ctx: AppContext, table: Any) -> int:
    async with ctx.engines.read.connect() as conn:
        return int((await conn.execute(select(func.count()).select_from(table))).scalar_one())


async def reserved(ctx: AppContext, set_id: str) -> int:
    async with ctx.engines.read.connect() as conn:
        return int(
            (
                await conn.execute(
                    select(mandate_sets.c.reserved).where(mandate_sets.c.id == set_id)
                )
            ).scalar_one()
        )


async def audit_rows(ctx: AppContext) -> list[Any]:
    async with ctx.engines.read.connect() as conn:
        return list((await conn.execute(select(audit_log).order_by(audit_log.c.seq))).all())


async def last_decision(ctx: AppContext) -> tuple[str, str | None, str | None]:
    row = (await audit_rows(ctx))[-1]
    return row.action, row.decision, row.subject


def error_of(response: httpx2.Response) -> tuple[int, str, str | None]:
    error = response.json()["error"]
    return response.status_code, error["code"], error["rule"]


@pytest.fixture
def confirm_for(
    ctx: AppContext,
    make_agent_client: Callable[[Jwk | None], httpx2.AsyncClient],
    proposal_body: Body,
) -> Callable[[Jwk], Awaitable[Any]]:
    """Confirm limits for another agent key (a card is already saved)."""

    async def run(key: Jwk) -> Any:
        client = make_agent_client(key)
        answer = await client.post(
            "/agent/v1/limits/proposals",
            json=proposal_body(agent_jwk=keys.public_jwk(key)),
            headers={"Idempotency-Key": str(uuid.uuid4())},
        )
        assert answer.status_code == 201, answer.text
        proposal_id = answer.json()["proposal_id"]
        assert await limits.confirm(ctx, proposal_id) == "confirmed"
        data = (await client.get(f"/agent/v1/limits/proposals/{proposal_id}")).json()

        @dataclass(frozen=True)
        class Other:
            agent_key: Jwk
            payment: str
            issuer: str
            card_id: str
            mandate_set_id: str

        return Other(
            key,
            data["mandates"]["payment"],
            data["issuer"],
            data["instrument"]["id"],
            data["mandate_set_id"],
        )

    return run


# 201: allowed.


async def test_allowed_issues_one_token_and_reserves(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    make_confirmed_set: Callable[..., Awaitable[Any]],
    capsys: pytest.CaptureFixture[str],
) -> None:
    conf = await make_confirmed_set()
    buy = purchase(conf)
    answer = await post(agent_client, buy.body)
    assert answer.status_code == 201, answer.text
    body = answer.json()
    assert list(body) == ["payment_request_id", "status", "token", "token_expires_at"]
    assert body["status"] == "allowed"
    assert body["payment_request_id"].startswith("pr_")
    token = body["token"]
    assert TOKEN_RE.match(token)
    assert body["token_expires_at"] == rfc3339(START + 600) == "2026-12-06T10:25:00Z"

    pr_id = body["payment_request_id"]
    row = await request_row(ctx, pr_id)
    assert row.state == "allowed"
    assert row.live == 1
    assert row.mandate_set_id == conf.mandate_set_id
    assert row.agent_kid == keys.kid_of(conf.agent_key)
    assert row.shop_id == cs.SHOP_A.id
    assert row.transaction_id == checkout_hash(buy.checkout_jwt)
    assert row.checkout_id == "chk_1"
    assert row.checkout_jwt == buy.checkout_jwt
    assert (row.amount, row.currency) == (2500, "GEL")
    assert row.closed_payment == buy.chain
    assert row.closed_digest == receipts.chain_reference(buy.chain)
    assert row.broken_limits is None and row.error_receipt is None
    assert row.decided_at == START

    # Every column the shop door (T16) relies on.
    tok = await token_row(ctx, pr_id)
    assert tok.id == hashlib.sha256(token.encode()).hexdigest()
    assert tok.token_clear == token
    assert tok.payment_request_id == pr_id
    assert tok.shop_id == cs.SHOP_A.id
    assert tok.transaction_id == checkout_hash(buy.checkout_jwt)
    assert (tok.amount, tok.currency) == (2500, "GEL")
    assert tok.card_id == conf.card_id
    assert tok.state == "issued"
    assert (tok.issued_at, tok.expires_at) == (START, START + 600)
    assert await reserved(ctx, conf.mandate_set_id) == 2500

    assert await last_decision(ctx) == ("payment_request", "allowed", pr_id)
    rows = await audit_rows(ctx)
    assert all(token not in f"{r.detail}{r.subject}" for r in rows)
    logs = capsys.readouterr()
    assert token not in logs.out + logs.err
    assert token[5:13] not in logs.out + logs.err


async def test_get_shows_issued_token_and_other_key_is_not_found(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    make_agent_client: Callable[[Jwk | None], httpx2.AsyncClient],
    make_confirmed_set: Callable[..., Awaitable[Any]],
    confirm_for: Callable[[Jwk], Awaitable[Any]],
    other_agent_key: Jwk,
) -> None:
    conf = await make_confirmed_set()
    created = (await post(agent_client, purchase(conf).body)).json()
    pr_id = created["payment_request_id"]
    read = await agent_client.get(f"{PATH}/{pr_id}")
    assert read.status_code == 200
    assert read.json() == {
        "status": "allowed",
        "token": created["token"],
        "token_expires_at": created["token_expires_at"],
        "token_state": "issued",
    }
    await confirm_for(other_agent_key)  # the other key is known to the layer
    other = make_agent_client(other_agent_key)
    assert error_of(await other.get(f"{PATH}/{pr_id}")) == (404, "not_found", None)
    assert error_of(await release(other, pr_id)) == (404, "not_found", None)
    assert (await token_row(ctx, pr_id)).state == "issued"
    assert error_of(await agent_client.get(f"{PATH}/pr_nope")) == (404, "not_found", None)


async def test_get_shows_payment_after_charge(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    make_confirmed_set: Callable[..., Awaitable[Any]],
) -> None:
    conf = await make_confirmed_set()
    created = (await post(agent_client, purchase(conf).body)).json()
    pr_id = created["payment_request_id"]
    tok = await token_row(ctx, pr_id)
    # What the shop door does at a charge (T16): redeem, insert the payment, move the ledger.
    async with ctx.engines.write.begin() as conn:
        await conn.execute(
            update(payment_tokens)
            .where(payment_tokens.c.id == tok.id)
            .values(state="redeemed", token_clear=None, ended_at=START)
        )
        await conn.execute(
            payments.insert().values(
                id="pay_1",
                token_id=tok.id,
                payment_request_id=pr_id,
                mandate_set_id=conf.mandate_set_id,
                shop_id=cs.SHOP_A.id,
                shop_order_ref="o1",
                card_id=conf.card_id,
                flitt_order_id="gaia26-pay-1",
                amount=2500,
                currency="GEL",
                state="charging",
                created_at=START,
                updated_at=START,
            )
        )
    read = (await agent_client.get(f"{PATH}/{pr_id}")).json()
    assert read == {
        "status": "allowed",
        "token_expires_at": created["token_expires_at"],
        "token_state": "redeemed",
        "payment": {"payment_id": "pay_1", "status": "charging"},
    }
    # Declined: the reservation goes back (as T16 does); a release now finds it redeemed.
    async with ctx.engines.write.begin() as conn:
        await conn.execute(
            update(payments)
            .where(payments.c.id == "pay_1")
            .values(state="declined", decline_reason="x")
        )
        await conn.execute(
            update(mandate_sets).where(mandate_sets.c.id == conf.mandate_set_id).values(reserved=0)
        )
    released = await release(agent_client, pr_id)
    assert released.status_code == 409
    assert released.json()["token_state"] == "redeemed"
    assert released.json()["error"]["code"] == "token_not_releasable"


# 201 replay and key reuse.


async def test_same_key_same_body_replays_the_201(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    make_confirmed_set: Callable[..., Awaitable[Any]],
) -> None:
    conf = await make_confirmed_set()
    raw = json.dumps(purchase(conf).body).encode()
    key = str(uuid.uuid4())
    first = await post(agent_client, raw, key)
    again = await post(agent_client, raw, key)
    assert first.status_code == again.status_code == 201
    assert again.json() == first.json()
    assert await count(ctx, payment_requests) == 1
    assert await count(ctx, payment_tokens) == 1
    assert await reserved(ctx, conf.mandate_set_id) == 2500

    pr_id = first.json()["payment_request_id"]
    assert (await release(agent_client, pr_id)).status_code == 200
    after = await post(agent_client, raw, key)
    assert after.status_code == 201
    assert after.json() == {**first.json(), "token": None, "status": "allowed"}
    assert first.json()["token"] not in after.text


async def test_same_key_other_body_is_reused(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    make_confirmed_set: Callable[..., Awaitable[Any]],
) -> None:
    conf = await make_confirmed_set()
    key = str(uuid.uuid4())
    assert (await post(agent_client, purchase(conf).body, key)).status_code == 201
    other = await post(agent_client, purchase(conf, checkout_id="chk_2").body, key)
    assert error_of(other) == (422, "idempotency_key_reused", None)
    assert await count(ctx, payment_requests) == 1
    assert (await last_decision(ctx))[1] == "idempotency_key_reused"


async def test_missing_key_and_bad_body(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    make_confirmed_set: Callable[..., Awaitable[Any]],
) -> None:
    conf = await make_confirmed_set()
    missing = await agent_client.post(PATH, json=purchase(conf).body)
    assert error_of(missing) == (422, "idempotency_key_missing", None)
    bad = await post(agent_client, {"checkout_jwt": "x"})
    assert error_of(bad) == (422, "request_invalid", "payment_mandate")
    wrong_type = await post(agent_client, {"payment_mandate": 1, "checkout_jwt": "x"})
    assert error_of(wrong_type) == (422, "request_invalid", "payment_mandate")
    assert await count(ctx, payment_requests) == 0
    decisions = [r.decision for r in await audit_rows(ctx)][-3:]
    assert decisions == ["idempotency_key_missing", "request_invalid", "request_invalid"]


# 202: pending approval.


async def test_amount_over_the_range_pauses(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    make_confirmed_set: Callable[..., Awaitable[Any]],
) -> None:
    conf = await make_confirmed_set()
    buy = purchase(conf, amount=15000)
    answer = await post(agent_client, buy.body)
    assert answer.status_code == 202, answer.text
    assert answer.headers["Retry-After"] == "2"
    body = answer.json()
    pr_id = body["payment_request_id"]
    assert body == {
        "payment_request_id": pr_id,
        "status": "pending_approval",
        "approval_url": f"http://localhost:8090/approvals/{pr_id}",
        "broken_limits": [{"rule": "payment.amount_range", "limit": 10000, "requested": 15000}],
        "approval_expires_at": "2026-12-06T10:30:00Z",
    }
    row = await request_row(ctx, pr_id)
    assert (row.state, row.live, row.approval_expires_at) == ("pending_approval", 1, START + 900)
    assert json.loads(row.broken_limits) == body["broken_limits"]
    assert row.checkout_jwt == buy.checkout_jwt
    assert row.closed_digest == receipts.chain_reference(buy.chain)
    assert await token_row(ctx, pr_id) is None
    assert await reserved(ctx, conf.mandate_set_id) == 0
    assert await last_decision(ctx) == ("payment_request", "pending_approval", pr_id)
    read = (await agent_client.get(f"{PATH}/{pr_id}")).json()
    assert read == {
        "status": "pending_approval",
        "broken_limits": body["broken_limits"],
        "approval_expires_at": body["approval_expires_at"],
    }


async def test_budget_pauses_with_spent_and_remaining(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    make_confirmed_set: Callable[..., Awaitable[Any]],
) -> None:
    conf = await make_confirmed_set()  # 100.00 per purchase, 200.00 in total
    for n in range(2):
        ok = await post(agent_client, purchase(conf, amount=9000, checkout_id=f"c{n}").body)
        assert ok.status_code == 201
    third = await post(agent_client, purchase(conf, amount=9000, checkout_id="c3").body)
    assert third.status_code == 202
    assert third.json()["broken_limits"] == [
        {"rule": "payment.budget", "limit": 20000, "requested": 9000, "spent": 0, "remaining": 2000}
    ]
    assert await reserved(ctx, conf.mandate_set_id) == 18000


async def test_reserve_with_zero_rows_pauses_with_budget(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    make_confirmed_set: Callable[..., Awaitable[Any]],
    monkeypatch: pytest.MonkeyPatch,
) -> None:
    conf = await make_confirmed_set()

    async def refused(*_args: Any) -> bool:
        return False

    monkeypatch.setattr(service, "_reserve", refused)
    answer = await post(agent_client, purchase(conf).body)
    assert answer.status_code == 202
    assert answer.json()["broken_limits"] == [
        {
            "rule": "payment.budget",
            "limit": 20000,
            "requested": 2500,
            "spent": 0,
            "remaining": 20000,
        }
    ]
    assert await count(ctx, payment_tokens) == 0
    assert await reserved(ctx, conf.mandate_set_id) == 0


# 403: denied.


async def test_deny_from_row_3_on_carries_a_signed_receipt(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    make_confirmed_set: Callable[..., Awaitable[Any]],
) -> None:
    conf = await make_confirmed_set()
    buy = purchase(conf, card_id="card_other")
    key = str(uuid.uuid4())
    answer = await post(agent_client, buy.body, key)
    assert error_of(answer) == (403, "mandate_scope_mismatch", "payment_instrument")
    body = answer.json()
    pr_id = body["payment_request_id"]
    assert list(body) == ["error", "payment_request_id", "status", "receipt"]
    assert body["status"] == "denied"
    receipt = receipts.verify_receipt(body["receipt"], ctx.keys.jwks()["keys"])
    assert isinstance(receipt, receipts.ErrorReceipt)
    assert (receipt.payment_id, receipt.error) == (pr_id, "mandate_scope_mismatch")
    assert receipt.reference == receipts.chain_reference(buy.chain)
    row = await request_row(ctx, pr_id)
    assert (row.state, row.live) == ("denied", 0)
    assert (row.deny_code, row.deny_rule) == ("mandate_scope_mismatch", "payment_instrument")
    assert row.error_receipt == body["receipt"]
    assert row.checkout_jwt == buy.checkout_jwt
    assert await reserved(ctx, conf.mandate_set_id) == 0
    assert await last_decision(ctx) == ("payment_request", "denied", pr_id)
    # The same key replays the stored 403 with the same receipt.
    again = await post(agent_client, buy.body, key)
    assert again.status_code == 403
    assert {k: v for k, v in again.json().items() if k != "error"} == {
        k: v for k, v in body.items() if k != "error"
    }
    read = (await agent_client.get(f"{PATH}/{pr_id}")).json()
    assert read["status"] == "denied"
    assert read["error"]["code"] == "mandate_scope_mismatch"
    # A release of a denied request leaves it as it is.
    rel = await release(agent_client, pr_id)
    assert rel.status_code == 200
    assert rel.json()["status"] == "denied"


async def test_deny_at_row_1_writes_a_row_without_receipt(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    make_confirmed_set: Callable[..., Awaitable[Any]],
) -> None:
    conf = await make_confirmed_set()
    answer = await post(agent_client, {**purchase(conf).body, "payment_mandate": "garbage"})
    status, code, _rule = error_of(answer)
    assert (status, code) == (403, "mandate_invalid_signature")
    body = answer.json()
    assert "receipt" not in body
    row = await request_row(ctx, body["payment_request_id"])
    assert (row.state, row.live, row.mandate_set_id, row.error_receipt) == (
        "denied",
        0,
        None,
        None,
    )


async def test_card_not_saved_writes_no_row_and_the_key_works_later(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    make_confirmed_set: Callable[..., Awaitable[Any]],
) -> None:
    conf = await make_confirmed_set()
    async with ctx.engines.write.begin() as conn:
        await conn.execute(update(cards).where(cards.c.id == conf.card_id).values(state="failed"))
    key = str(uuid.uuid4())
    body = purchase(conf).body
    answer = await post(agent_client, body, key)
    assert error_of(answer) == (409, "card_not_saved", None)
    assert set(answer.json()) == {"error"}
    assert await count(ctx, payment_requests) == 0
    assert (await last_decision(ctx))[1] == "card_not_saved"
    async with ctx.engines.write.begin() as conn:
        await conn.execute(update(cards).where(cards.c.id == conf.card_id).values(state="saved"))
    assert (await post(agent_client, body, key)).status_code == 201


async def test_gateway_down_is_503_and_a_retry_is_evaluated_again(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    make_confirmed_set: Callable[..., Awaitable[Any]],
    gateway: Gateway,
) -> None:
    conf = await make_confirmed_set()
    gateway.up = False
    key = str(uuid.uuid4())
    body = purchase(conf).body
    answer = await post(agent_client, body, key)
    assert error_of(answer) == (503, "gateway_unreachable", None)
    error = answer.json()["error"]
    assert error["retryable"] is True
    assert "http://mock-gateway-a.localhost:8091/.well-known/ucp" in error["message"]
    assert await count(ctx, payment_requests) == 0
    assert (await last_decision(ctx))[1] == "gateway_unreachable"
    gateway.up = True
    assert (await post(agent_client, body, key)).status_code == 201


# Replay of a live checkout (row 18).


async def test_live_checkout_by_the_same_and_by_another_agent(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    make_agent_client: Callable[[Jwk | None], httpx2.AsyncClient],
    make_confirmed_set: Callable[..., Awaitable[Any]],
    confirm_for: Callable[[Jwk], Awaitable[Any]],
    other_agent_key: Jwk,
) -> None:
    conf = await make_confirmed_set()
    buy = purchase(conf)
    first = (await post(agent_client, buy.body)).json()
    same = await post(agent_client, buy.body)  # new key, same checkout
    assert error_of(same) == (403, "transaction_replayed", None)
    assert same.json()["live_payment_request_id"] == first["payment_request_id"]
    assert "receipt" in same.json()
    replay_row = await request_row(ctx, same.json()["payment_request_id"])
    assert (replay_row.state, replay_row.live) == ("denied", 0)

    other = await confirm_for(other_agent_key)
    theirs = purchase(other, agent_key=other_agent_key, checkout_jwt=buy.checkout_jwt)
    answer = await post(make_agent_client(other_agent_key), theirs.body)
    assert error_of(answer) == (403, "transaction_replayed", None)
    assert "live_payment_request_id" not in answer.json()
    assert await count(ctx, payment_tokens) == 1
    assert await reserved(ctx, conf.mandate_set_id) == 2500
    assert await reserved(ctx, other.mandate_set_id) == 0


# Release.


async def test_release_returns_the_budget_and_a_second_release_changes_nothing(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    make_confirmed_set: Callable[..., Awaitable[Any]],
) -> None:
    conf = await make_confirmed_set()
    buy = purchase(conf)
    created = (await post(agent_client, buy.body)).json()
    pr_id = created["payment_request_id"]
    key = str(uuid.uuid4())
    answer = await release(agent_client, pr_id, key, reason="price_changed")
    assert answer.status_code == 200
    expected = {
        "status": "allowed",
        "token_expires_at": created["token_expires_at"],
        "token_state": "released",
    }
    assert answer.json() == expected
    tok = await token_row(ctx, pr_id)
    assert (tok.state, tok.token_clear, tok.end_reason, tok.ended_at) == (
        "released",
        None,
        "price_changed",
        START,
    )
    assert (await request_row(ctx, pr_id)).live == 0
    assert await reserved(ctx, conf.mandate_set_id) == 0
    assert (await last_decision(ctx))[:2] == ("token_released", "released")
    audits = await count(ctx, audit_log)
    assert (await release(agent_client, pr_id, key, reason="price_changed")).json() == expected
    assert (await release(agent_client, pr_id)).json() == expected
    assert await count(ctx, audit_log) == audits
    reused = await release(agent_client, pr_id, key, reason="abandoned")
    assert error_of(reused) == (422, "idempotency_key_reused", None)
    # The checkout is no longer live: a new request with a new key gets a new token.
    assert (await post(agent_client, buy.body)).status_code == 201


async def test_release_of_a_pending_request_refuses_it(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    make_confirmed_set: Callable[..., Awaitable[Any]],
) -> None:
    conf = await make_confirmed_set()
    pr_id = (await post(agent_client, purchase(conf, amount=15000).body)).json()[
        "payment_request_id"
    ]
    answer = await release(agent_client, pr_id)
    assert answer.status_code == 200
    assert answer.json()["status"] == "refused"
    row = await request_row(ctx, pr_id)
    assert (row.state, row.live, row.message, row.decided_at) == (
        "refused",
        0,
        "released_by_agent",
        START,
    )
    assert await reserved(ctx, conf.mandate_set_id) == 0
    assert (await last_decision(ctx))[:2] == ("payment_request_released", "refused")


async def test_release_body_must_name_a_reason(
    agent_client: httpx2.AsyncClient, make_confirmed_set: Callable[..., Awaitable[Any]]
) -> None:
    conf = await make_confirmed_set()
    pr_id = (await post(agent_client, purchase(conf).body)).json()["payment_request_id"]
    answer = await agent_client.post(
        f"{PATH}/{pr_id}/release",
        json={"reason": "bored"},
        headers={"Idempotency-Key": str(uuid.uuid4())},
    )
    assert error_of(answer) == (422, "request_invalid", "reason")


async def test_expired_token_is_swept_by_the_next_request(
    ctx: AppContext,
    clock: Any,
    agent_client: httpx2.AsyncClient,
    make_confirmed_set: Callable[..., Awaitable[Any]],
) -> None:
    conf = await make_confirmed_set()
    first = (await post(agent_client, purchase(conf).body)).json()
    pr_id = first["payment_request_id"]
    clock.advance(600)
    read = (await agent_client.get(f"{PATH}/{pr_id}")).json()
    assert read["token_state"] == "expired" and "token" not in read
    gone = await release(agent_client, pr_id)
    assert gone.status_code == 409
    assert gone.json()["token_state"] == "expired"
    second = await post(agent_client, purchase(conf, checkout_id="chk_2", now=START + 600).body)
    assert second.status_code == 201
    tok = await token_row(ctx, pr_id)
    assert (tok.state, tok.token_clear, tok.ended_at) == ("expired", None, START + 600)
    assert (await request_row(ctx, pr_id)).live == 0
    assert await reserved(ctx, conf.mandate_set_id) == 2500


async def test_the_shop_void_path_matches_the_shop(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    make_confirmed_set: Callable[..., Awaitable[Any]],
) -> None:
    conf = await make_confirmed_set()
    created = (await post(agent_client, purchase(conf).body)).json()
    token_id = service.token_id_of(created["token"])
    other = await service.release(ctx, token_id=token_id, shop_id=cs.SHOP_B.id, reason="void")
    assert other is None
    done = await service.release(ctx, token_id=token_id, shop_id=cs.SHOP_A.id, reason="void")
    assert done == service.ReleaseResult(created["payment_request_id"], "allowed", "released", True)
    assert await reserved(ctx, conf.mandate_set_id) == 0
