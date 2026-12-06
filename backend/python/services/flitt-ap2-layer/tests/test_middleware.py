"""Plain ASGI middleware: request id, body bound, tunnel filter, page headers."""

from collections.abc import Callable
from typing import Any

import httpx2
import pytest
from fastapi import FastAPI, Request

from flitt_ap2_layer.api.middleware import BODY_LIMIT, tunnel_host
from flitt_ap2_layer.settings import Settings

pytestmark = pytest.mark.anyio

CSP = "default-src 'self'; frame-ancestors 'none'"


@pytest.fixture
def echo(app: FastAPI) -> FastAPI:
    async def size(request: Request) -> dict[str, int]:
        return {"size": len(await request.body())}

    app.add_api_route("/agent/v1/test/echo", size, methods=["POST"])
    return app


async def test_every_response_has_a_new_request_id(client: httpx2.AsyncClient) -> None:
    first = await client.get("/healthz")
    second = await client.get("/healthz")
    assert first.headers["x-request-id"] != second.headers["x-request-id"]


async def test_body_at_the_bound_passes(echo: FastAPI, client: httpx2.AsyncClient) -> None:
    response = await client.post("/agent/v1/test/echo", content=b"x" * BODY_LIMIT)
    assert response.status_code == 200 and response.json() == {"size": BODY_LIMIT}


async def test_body_over_the_bound_is_400(echo: FastAPI, client: httpx2.AsyncClient) -> None:
    response = await client.post("/agent/v1/test/echo", content=b"x" * (BODY_LIMIT + 1))
    assert response.status_code == 400
    error = response.json()["error"]
    assert error["code"] == "request_invalid" and error["rule"] == "body.size"
    assert error["request_id"] == response.headers["x-request-id"]


async def test_streamed_body_over_the_bound_is_400(
    echo: FastAPI, client: httpx2.AsyncClient
) -> None:
    async def chunks():  # noqa: ANN202 - async generator body without a declared length
        for _ in range(5):
            yield b"y" * (64 * 1024)

    response = await client.post("/agent/v1/test/echo", content=chunks())
    assert response.status_code == 400
    assert response.json()["error"]["rule"] == "body.size"


def test_tunnel_host() -> None:
    assert tunnel_host("", "http://localhost:8090") is None
    assert tunnel_host("http://localhost:1234", "http://localhost:8090") is None
    assert tunnel_host("https://Abc.trycloudflare.com", "http://localhost:8090") == (
        "abc.trycloudflare.com"
    )


async def test_tunnel_filter_lets_only_the_callback_through(
    make_settings: Callable[..., Settings], make_app: Callable[..., Any]
) -> None:
    settings = make_settings(flitt_callback_base_url="https://abc.trycloudflare.com")
    app: FastAPI = await make_app(settings)

    async def callback() -> dict[str, bool]:
        return {"ok": True}

    app.add_api_route("/flitt/callback", callback, methods=["POST"])
    transport = httpx2.ASGITransport(app=app)
    async with httpx2.AsyncClient(
        transport=transport, base_url="https://abc.trycloudflare.com"
    ) as tunnel:
        for path in ("/healthz", "/docs", "/openapi.json", "/.well-known/jwks.json", "/login"):
            assert (await tunnel.get(path)).status_code == 404, path
        assert (await tunnel.post("/flitt/callback")).status_code == 200
    async with httpx2.AsyncClient(transport=transport, base_url="http://localhost:8090") as local:
        assert (await local.get("/healthz")).status_code == 200
        assert (await local.get("/openapi.json")).status_code == 200


async def test_pages_carry_csp_and_json_doors_do_not(client: httpx2.AsyncClient) -> None:
    page = await client.get("/no-such-page")
    assert page.headers["content-security-policy"] == CSP
    assert "content-security-policy" not in (await client.get("/healthz")).headers
    css = await client.get("/static/base.css")
    assert css.status_code == 200 and "--paper: #f3f4f1" in css.text


async def test_docs_and_openapi_are_served(client: httpx2.AsyncClient) -> None:
    assert (await client.get("/docs")).status_code == 200
    schema = (await client.get("/openapi.json")).json()
    assert "/healthz" in schema["paths"]
    assert "ErrorBody" in schema["components"]["schemas"]
