"""Check C2: a dependency reads the raw body and the body model still parses.

Also confirms that httpx2 offers ASGITransport and MockTransport, which the tests rely on.
"""

import hashlib
from typing import Annotated

import httpx2
import pytest
from fastapi import Depends, FastAPI, Request
from pydantic import BaseModel

pytestmark = pytest.mark.anyio


class Body(BaseModel):
    amount: int
    note: str


async def raw_body_digest(request: Request) -> str:
    return hashlib.sha256(await request.body()).hexdigest()


def build_app() -> FastAPI:
    app = FastAPI()

    @app.post("/echo")
    async def echo(
        body: Body, digest: Annotated[str, Depends(raw_body_digest)]
    ) -> dict[str, object]:
        return {"amount": body.amount, "note": body.note, "digest": digest}

    return app


async def test_dependency_reads_raw_body_and_model_parses() -> None:
    raw = b'{"note": "two  spaces kept",   "amount": 8000}'
    transport = httpx2.ASGITransport(app=build_app())
    async with httpx2.AsyncClient(transport=transport, base_url="http://layer.test") as client:
        response = await client.post(
            "/echo", content=raw, headers={"content-type": "application/json"}
        )
    assert response.status_code == 200
    assert response.json() == {
        "amount": 8000,
        "note": "two  spaces kept",
        "digest": hashlib.sha256(raw).hexdigest(),
    }


async def test_mock_transport_answers_without_network() -> None:
    seen: list[httpx2.Request] = []

    def handler(request: httpx2.Request) -> httpx2.Response:
        seen.append(request)
        return httpx2.Response(200, json={"ok": True})

    async with httpx2.AsyncClient(transport=httpx2.MockTransport(handler)) as client:
        response = await client.post("https://pay.flitt.com/api/status/order_id", json={"a": 1})
    assert response.json() == {"ok": True}
    assert seen[0].url.host == "pay.flitt.com"
