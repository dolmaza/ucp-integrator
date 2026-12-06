"""Fixtures for agent-door tests (T14; reused by the payment-request tests).

- `agent_key`, `other_agent_key`: private ES256 JWKs of two agents.
- `make_agent_client(key=None)`: an `httpx2.AsyncClient` on the app (base URL
  `http://localhost:8090`) that signs every request with `SignAuth(key, include_alg=False)`;
  `key=None` gives an unsigned client.
- `agent_client`: `make_agent_client(agent_key)`.
- `proposal_body(**overrides)`: a valid proposal body for `agent_key` (shop A, 100.00 GEL per
  purchase, 200.00 GEL in total); an override of `None` removes the field.
- `hand_sign(request, key, *, created=None, covered=None, label="sig1", append=False)`:
  signs an `httpx2.Request` in place with the library directly, to build requests
  `SignAuth` never sends (old `created`, missing components, two labels).
- `save_card()`: saves the simulated card; returns its id.
- `make_confirmed_set(**overrides)`: proposes limits through the agent door, saves a card,
  confirms through `services.limits.confirm`, and returns a `ConfirmedSet` with the agent's
  read of the confirmed proposal.
"""

import datetime
import time
import uuid
from collections.abc import AsyncIterator, Awaitable, Callable, Sequence
from contextlib import AsyncExitStack
from dataclasses import dataclass
from typing import Any

import httpx2
import pytest
from fastapi import FastAPI
from http_message_signatures import HTTPMessageSigner, MappingKeyResolver
from http_message_signatures.algorithms import ECDSA_P256_SHA256
from http_message_signatures.httpx2 import adapt_message

from ap2_mandates import httpsig, keys
from ap2_mandates.keys import Jwk
from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.services import cards, limits

BASE_URL = "http://localhost:8090"
SHOP_A = "mock-gateway-a.localhost"


@dataclass(frozen=True)
class ConfirmedSet:
    """A confirmed proposal as the agent reads it."""

    agent_key: Jwk
    proposal_id: str
    mandate_set_id: str
    checkout: str
    payment: str
    instrument: dict[str, str]
    issuer: str
    card_id: str


@pytest.fixture
def agent_key() -> Jwk:
    return keys.generate_es256()


@pytest.fixture
def other_agent_key() -> Jwk:
    return keys.generate_es256()


@pytest.fixture
async def make_agent_client(
    app: FastAPI,
) -> AsyncIterator[Callable[[Jwk | None], httpx2.AsyncClient]]:
    async with AsyncExitStack() as stack:

        def factory(key: Jwk | None = None) -> httpx2.AsyncClient:
            transport = httpx2.ASGITransport(app=app, raise_app_exceptions=False)
            auth = None if key is None else httpsig.SignAuth(key, include_alg=False)
            client = httpx2.AsyncClient(transport=transport, base_url=BASE_URL, auth=auth)
            stack.push_async_callback(client.aclose)
            return client

        yield factory


@pytest.fixture
def agent_client(
    make_agent_client: Callable[[Jwk | None], httpx2.AsyncClient], agent_key: Jwk
) -> httpx2.AsyncClient:
    return make_agent_client(agent_key)


@pytest.fixture
def proposal_body(agent_key: Jwk) -> Callable[..., dict[str, Any]]:
    def build(**overrides: Any) -> dict[str, Any]:
        body: dict[str, Any] = {
            "agent_jwk": keys.public_jwk(agent_key),
            "kind": "general",
            "currency": "GEL",
            "amount_max": 10000,
            "budget_max": 20000,
            "shop_ids": [SHOP_A],
            "valid_days": 7,
            "note": "Weekly groceries",
        }
        for name, value in overrides.items():
            if value is None:
                body.pop(name, None)
            else:
                body[name] = value
        return body

    return build


@pytest.fixture
def hand_sign() -> Callable[..., None]:
    def sign(
        request: httpx2.Request,
        key: Jwk,
        *,
        created: int | None = None,
        covered: Sequence[str] | None = None,
        label: str = "sig1",
        append: bool = False,
    ) -> None:
        kid = keys.kid_of(key)
        private = keys.to_key(key).private_key
        assert private is not None
        signer = HTTPMessageSigner(
            signature_algorithm=ECDSA_P256_SHA256,
            key_resolver=MappingKeyResolver(public_keys={}, private_keys={kid: private}),
        )
        body = request.content
        if body and "content-digest" not in request.headers:
            request.headers["content-digest"] = httpsig.content_digest(body)
        lines = list(request.headers.multi_items())
        if covered is None:
            covered = httpsig.required_components(request.method, str(request.url), lines, body)
        signer.sign(
            adapt_message(request),
            key_id=kid,
            created=datetime.datetime.fromtimestamp(created or int(time.time()), tz=datetime.UTC),
            label=label,
            covered_component_ids=covered,
            append_if_signature_exists=append,
            use_existing_digest="content-digest" in request.headers,
        )

    return sign


@pytest.fixture
def save_card(ctx: AppContext) -> Callable[[], Awaitable[str]]:
    async def run() -> str:
        return (await cards.start_save(ctx)).card_id

    return run


@pytest.fixture
def make_confirmed_set(
    ctx: AppContext,
    agent_client: httpx2.AsyncClient,
    agent_key: Jwk,
    proposal_body: Callable[..., dict[str, Any]],
    save_card: Callable[[], Awaitable[str]],
) -> Callable[..., Awaitable[ConfirmedSet]]:
    async def run(**overrides: Any) -> ConfirmedSet:
        answer = await agent_client.post(
            "/agent/v1/limits/proposals",
            json=proposal_body(**overrides),
            headers={"Idempotency-Key": str(uuid.uuid4())},
        )
        assert answer.status_code == 201, answer.text
        proposal_id = answer.json()["proposal_id"]
        card_id = await save_card()
        assert await limits.confirm(ctx, proposal_id) == "confirmed"
        read = await agent_client.get(f"/agent/v1/limits/proposals/{proposal_id}")
        assert read.status_code == 200, read.text
        data = read.json()
        return ConfirmedSet(
            agent_key=agent_key,
            proposal_id=proposal_id,
            mandate_set_id=data["mandate_set_id"],
            checkout=data["mandates"]["checkout"],
            payment=data["mandates"]["payment"],
            instrument=data["instrument"],
            issuer=data["issuer"],
            card_id=card_id,
        )

    return run
