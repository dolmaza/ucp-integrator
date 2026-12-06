"""Check C3: http-message-signatures verifies a request that an httpx2 hook signed.

The request is signed by the library's httpx2 event hook and received by a FastAPI
app, which verifies it from the raw body, the method, the URL and the header lines.
"""

from datetime import timedelta
from types import SimpleNamespace
from typing import Annotated

import httpx2
import pytest
from cryptography.hazmat.primitives.asymmetric import ec
from fastapi import Depends, FastAPI, HTTPException, Request
from http_message_signatures import (
    HTTPMessageVerifier,
    InvalidSignature,
    MappingKeyResolver,
    VerifyResult,
)
from http_message_signatures.algorithms import ECDSA_P256_SHA256
from http_message_signatures.httpx2 import SignatureHooks, SignatureHooksMode

pytestmark = pytest.mark.anyio

ORIGIN = "http://layer.test"
KEY_ID = "agent-key-1"
COVERED = ("@method", "@target-uri", "content-digest", "content-type")


def build_app(resolver: MappingKeyResolver) -> FastAPI:
    app = FastAPI()
    verifier = HTTPMessageVerifier(signature_algorithm=ECDSA_P256_SHA256, key_resolver=resolver)

    async def verified(request: Request) -> VerifyResult:
        body = await request.body()
        message = SimpleNamespace(
            method=request.method, url=str(request.url), headers=request.headers
        )
        try:
            results = verifier.verify(
                message,
                max_age=timedelta(seconds=300),
                require_components=COVERED,
                body=body,
            )
        except InvalidSignature as exc:
            raise HTTPException(status_code=401, detail=str(exc)) from exc
        return results[0]

    @app.post("/agent/v1/payment-requests")
    async def create(result: Annotated[VerifyResult, Depends(verified)]) -> dict[str, object]:
        return {"keyid": result.parameters["keyid"], "alg": result.parameters.get("alg")}

    return app


def build_client(app: FastAPI, resolver: MappingKeyResolver, *, sign: bool) -> httpx2.AsyncClient:
    hooks = SignatureHooks(
        SignatureHooksMode.SIGN_REQUEST,
        sign_options={
            "origin": ORIGIN,
            "signature_algorithm": ECDSA_P256_SHA256,
            "key_id": KEY_ID,
            "key_resolver": resolver,
            "covered_component_ids": COVERED,
            "label": "sig1",
        },
    )
    return httpx2.AsyncClient(
        transport=httpx2.ASGITransport(app=app),
        base_url=ORIGIN,
        event_hooks=hooks.async_event_hooks if sign else None,
    )


@pytest.fixture
def resolver() -> MappingKeyResolver:
    private_key = ec.generate_private_key(ec.SECP256R1())
    return MappingKeyResolver(
        public_keys={KEY_ID: private_key.public_key()}, private_keys={KEY_ID: private_key}
    )


async def test_signed_request_verifies(resolver: MappingKeyResolver) -> None:
    async with build_client(build_app(resolver), resolver, sign=True) as client:
        response = await client.post("/agent/v1/payment-requests?x=1", json={"amount": 8000})
    assert response.status_code == 200, response.text
    assert response.json()["keyid"] == KEY_ID


async def test_unsigned_request_is_refused(resolver: MappingKeyResolver) -> None:
    async with build_client(build_app(resolver), resolver, sign=False) as client:
        response = await client.post("/agent/v1/payment-requests", json={"amount": 8000})
    assert response.status_code == 401


async def test_changed_body_is_refused(resolver: MappingKeyResolver) -> None:
    app = build_app(resolver)
    captured: dict[str, str] = {}

    async def capture(request: httpx2.Request) -> None:
        captured.update(
            {k: v for k, v in request.headers.items() if k.startswith(("signature", "content-d"))}
        )

    async with build_client(app, resolver, sign=True) as client:
        client.event_hooks["request"].append(capture)
        await client.post("/agent/v1/payment-requests", json={"amount": 8000})
    assert {"signature", "signature-input", "content-digest"} <= set(captured)
    async with build_client(app, resolver, sign=False) as client:
        response = await client.post(
            "/agent/v1/payment-requests",
            content=b'{"amount":9000}',
            headers={"content-type": "application/json", **captured},
        )
    assert response.status_code == 401


async def test_unknown_key_is_refused(resolver: MappingKeyResolver) -> None:
    other = ec.generate_private_key(ec.SECP256R1())
    server_resolver = MappingKeyResolver(
        public_keys={"someone-else": other.public_key()}, private_keys={}
    )
    async with build_client(build_app(server_resolver), resolver, sign=True) as client:
        response = await client.post("/agent/v1/payment-requests", json={"amount": 8000})
    assert response.status_code == 401
