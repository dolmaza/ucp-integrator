"""The agent-door signature dependency: checks 0a and 0b (part 03, 2.1; D3 rows 8, 11)."""

import json
import time
import uuid
from collections.abc import Awaitable, Callable
from typing import Any

import httpx2
import pytest
from sqlalchemy import func, select

from ap2_mandates.keys import Jwk
from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db.schema import audit_log

pytestmark = pytest.mark.anyio

PROPOSALS = "/agent/v1/limits/proposals"

type ClientFactory = Callable[[Jwk | None], httpx2.AsyncClient]


async def audit_count(ctx: AppContext) -> int:
    async with ctx.engines.read.connect() as conn:
        return int((await conn.execute(select(func.count()).select_from(audit_log))).scalar_one())


def error_of(response: httpx2.Response) -> tuple[int, str, str | None]:
    error = response.json()["error"]
    return response.status_code, error["code"], error["rule"]


def proposal_request(
    client: httpx2.AsyncClient, body: dict[str, Any], *, key: str | None = None
) -> httpx2.Request:
    return client.build_request(
        "POST",
        PROPOSALS,
        content=json.dumps(body).encode(),
        headers={
            "content-type": "application/json",
            "idempotency-key": key or str(uuid.uuid4()),
        },
    )


async def test_valid_signature_is_accepted(
    agent_client: httpx2.AsyncClient, proposal_body: Callable[..., dict[str, Any]]
) -> None:
    response = await agent_client.post(
        PROPOSALS, json=proposal_body(), headers={"Idempotency-Key": str(uuid.uuid4())}
    )
    assert response.status_code == 201, response.text


async def test_unsigned_request_is_signature_missing(
    make_agent_client: ClientFactory,
    proposal_body: Callable[..., dict[str, Any]],
    ctx: AppContext,
    capsys: pytest.CaptureFixture[str],
) -> None:
    before = await audit_count(ctx)
    client = make_agent_client(None)
    response = await client.get(f"{PROPOSALS}/lp_x")
    assert error_of(response) == (401, "signature_missing", None)
    # A body without Content-Digest fails check 0a first.
    response = await client.post(
        PROPOSALS, json=proposal_body(), headers={"Idempotency-Key": str(uuid.uuid4())}
    )
    assert error_of(response) == (400, "digest_mismatch", None)
    assert await audit_count(ctx) == before  # logged, not audited [R8d]
    assert "agent_request_refused" in capsys.readouterr().err


async def test_unknown_key_is_key_not_found(
    make_agent_client: ClientFactory,
    make_confirmed_set: Callable[..., Awaitable[Any]],
    other_agent_key: Jwk,
) -> None:
    confirmed = await make_confirmed_set()
    stranger = make_agent_client(other_agent_key)
    response = await stranger.get(f"{PROPOSALS}/{confirmed.proposal_id}")
    assert error_of(response) == (401, "key_not_found", None)


async def test_proposal_key_must_be_the_body_key(
    make_agent_client: ClientFactory,
    proposal_body: Callable[..., dict[str, Any]],
    other_agent_key: Jwk,
) -> None:
    """Signed by one key while `agent_jwk` names another: no proof of possession."""
    response = await make_agent_client(other_agent_key).post(
        PROPOSALS, json=proposal_body(), headers={"Idempotency-Key": str(uuid.uuid4())}
    )
    assert error_of(response) == (401, "key_not_found", None)


async def test_tampered_body_is_digest_mismatch(
    make_agent_client: ClientFactory,
    agent_key: Jwk,
    proposal_body: Callable[..., dict[str, Any]],
    hand_sign: Callable[..., None],
    ctx: AppContext,
) -> None:
    client = make_agent_client(None)
    request = proposal_request(client, proposal_body())
    hand_sign(request, agent_key)
    tampered = client.build_request(
        "POST",
        PROPOSALS,
        content=json.dumps(proposal_body(amount_max=99999)).encode(),
        headers={k: v for k, v in request.headers.items() if k != "content-length"},
    )
    before = await audit_count(ctx)
    response = await client.send(tampered)
    assert error_of(response) == (400, "digest_mismatch", None)
    assert await audit_count(ctx) == before


async def test_stale_created_is_refused_with_server_time(
    make_agent_client: ClientFactory,
    agent_key: Jwk,
    proposal_body: Callable[..., dict[str, Any]],
    hand_sign: Callable[..., None],
) -> None:
    client = make_agent_client(None)
    request = proposal_request(client, proposal_body())
    hand_sign(request, agent_key, created=int(time.time()) - 360)
    response = await client.send(request)
    assert error_of(response) == (401, "signature_invalid", "signature.created")
    assert "server time" in response.json()["error"]["message"]


async def test_two_labels_are_refused(
    make_agent_client: ClientFactory,
    agent_key: Jwk,
    proposal_body: Callable[..., dict[str, Any]],
    hand_sign: Callable[..., None],
) -> None:
    client = make_agent_client(None)
    request = proposal_request(client, proposal_body())
    hand_sign(request, agent_key)
    hand_sign(request, agent_key, label="sig2", append=True)
    response = await client.send(request)
    assert error_of(response) == (401, "signature_invalid", "signature.multiple")


async def test_missing_component_is_refused(
    make_agent_client: ClientFactory,
    agent_key: Jwk,
    proposal_body: Callable[..., dict[str, Any]],
    hand_sign: Callable[..., None],
) -> None:
    """`Idempotency-Key` sent but not covered."""
    client = make_agent_client(None)
    request = proposal_request(client, proposal_body())
    covered = ["@method", "@authority", "@path", "content-type", "content-digest"]
    hand_sign(request, agent_key, covered=covered)
    response = await client.send(request)
    assert error_of(response) == (401, "signature_invalid", "signature.components")


async def test_stored_key_signs_a_later_call(
    agent_client: httpx2.AsyncClient, proposal_body: Callable[..., dict[str, Any]]
) -> None:
    """A key known only from a proposal (no mandate set yet) signs later calls."""
    created = await agent_client.post(
        PROPOSALS, json=proposal_body(), headers={"Idempotency-Key": str(uuid.uuid4())}
    )
    read = await agent_client.get(f"{PROPOSALS}/{created.json()['proposal_id']}")
    assert read.status_code == 200, read.text
    assert read.json()["status"] == "proposed"
