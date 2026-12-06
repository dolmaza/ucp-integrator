"""Fixtures for the user-door tests: a fake Flitt, a real-card-mode app, sign-in helpers.

- `fake_flitt`: a `FakeFlitt` behind `httpx2.MockTransport`; it answers the save order and
  the status read, records every call, and signs status answers with the public test
  secret.
- `real_app` / `real_client`: an app with `FLITT_CARD_MODE=real` whose outgoing calls go
  to `fake_flitt`.
- `sign_in(client)`: signs in with the demo user; returns the new CSRF token.
- `csrf_of(html)`: the `csrf_token` hidden field of a page.
"""

import json
import re
from collections.abc import AsyncIterator, Awaitable, Callable
from typing import Any

import httpx2
import pytest
from fastapi import FastAPI

from flitt_ap2_layer.flitt.signature import build_signature

SECRET = "test"
TOKEN = "made-up-rectoken-0f1e2d3c4b5a69788796a5b4c3d2e1f0"
MASKED = "444455XXXXXX1111"
CHECKOUT_URL = "https://pay.flitt.com/merchants/test/checkout/abc123"
DEMO_PASSWORD = "demo-password"


class FakeFlitt:
    """Flitt's three card-save endpoints, faked. Set `order_status` to steer status reads,
    `checkout_failure` to make the save order fail."""

    def __init__(self) -> None:
        self.calls: list[tuple[str, dict[str, Any]]] = []
        self.order_status = "approved"
        self.with_token = True
        self.checkout_failure: dict[str, Any] | None = None
        self.transport = httpx2.MockTransport(self.handle)

    def paths(self) -> list[str]:
        return [path for path, _ in self.calls]

    def status_fields(self, order_id: str) -> dict[str, Any]:
        """A signed status answer (also the shape of the return form and the callback)."""
        fields: dict[str, Any] = {
            "order_id": order_id,
            "merchant_id": 1549901,
            "order_status": self.order_status,
            "response_status": "success",
            "amount": 100,
            "actual_amount": 100,
            "currency": "GEL",
            "masked_card": MASKED,
            "rectoken_lifetime": "01.01.2027 00:00:00",
            "card_type": "VISA",
        }
        if self.with_token:
            fields["rectoken"] = TOKEN
            fields["response_signature_string"] = f"**********|{TOKEN}|..."
        fields["signature"] = build_signature(fields, SECRET)
        return fields

    def handle(self, request: httpx2.Request) -> httpx2.Response:
        sent = json.loads(request.content)["request"]
        path = request.url.path
        self.calls.append((path, sent))
        if path == "/api/checkout/url":
            if self.checkout_failure is not None:
                return httpx2.Response(200, json={"response": self.checkout_failure})
            answer = {"response_status": "success", "checkout_url": CHECKOUT_URL}
            return httpx2.Response(200, json={"response": answer})
        if path == "/api/status/order_id":
            return httpx2.Response(200, json={"response": self.status_fields(sent["order_id"])})
        return httpx2.Response(404)


@pytest.fixture
def fake_flitt() -> FakeFlitt:
    return FakeFlitt()


@pytest.fixture
async def real_app(
    make_app: Callable[..., Any], make_settings: Any, fake_flitt: FakeFlitt
) -> FastAPI:
    return await make_app(make_settings(flitt_card_mode="real"), transport=fake_flitt.transport)


@pytest.fixture
async def real_client(real_app: FastAPI) -> AsyncIterator[httpx2.AsyncClient]:
    transport = httpx2.ASGITransport(app=real_app, raise_app_exceptions=False)
    async with httpx2.AsyncClient(transport=transport, base_url="http://localhost:8090") as c:
        yield c


def _csrf_of(html: str) -> str:
    found = re.search(r'name="csrf_token" value="([^"]*)"', html)
    assert found is not None, "page has no csrf_token field"
    return found.group(1)


@pytest.fixture
def csrf_of() -> Callable[[str], str]:
    return _csrf_of


@pytest.fixture
def sign_in() -> Callable[..., Awaitable[str]]:
    async def run(client: httpx2.AsyncClient, next_path: str = "") -> str:
        page = await client.get("/login")
        form = {
            "csrf_token": _csrf_of(page.text),
            "name": "demo",
            "password": DEMO_PASSWORD,
            "next": next_path,
        }
        answer = await client.post("/login", data=form)
        assert answer.status_code == 303
        return _csrf_of((await client.get("/card")).text)

    return run
