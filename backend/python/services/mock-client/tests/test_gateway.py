"""The stand-in gateway: profile `keys[]` and signed checkouts, one key per host."""

import httpx2
import pytest
from starlette.applications import Starlette

from ap2_mandates import checkout_jwt, keys
from ap2_mandates.errors import Ap2Error
from mock_client.gateway import create_gateway_app
from mock_client.settings import SHOP_A, SHOP_B, Settings

pytestmark = pytest.mark.anyio

LINES = {"line_items": [{"item": {"id": "tea-01", "title": "Tea", "price": 4000}, "quantity": 2}]}


def client(app: Starlette) -> httpx2.AsyncClient:
    return httpx2.AsyncClient(transport=httpx2.ASGITransport(app=app))


async def fetch(c: httpx2.AsyncClient, host: str) -> tuple[dict, str]:
    profile = (await c.get(f"http://{host}:8091/.well-known/ucp")).json()
    created = await c.post(f"http://{host}:8091/checkout-sessions", json=LINES)
    assert created.status_code == 201
    checkout = created.json()
    return profile, checkout_jwt.attach(checkout, checkout["ap2"]["merchant_authorization"])


async def test_checkout_verifies_under_its_own_hosts_profile(gateway_app: Starlette) -> None:
    async with client(gateway_app) as c:
        profile_a, jwt_a = await fetch(c, SHOP_A)
        profile_b, jwt_b = await fetch(c, SHOP_B)

    checkout = checkout_jwt.verify_checkout_jwt(jwt_a, profile_a["keys"])
    assert checkout["currency"] == "GEL"
    assert checkout["merchant"]["id"] == SHOP_A
    assert {"type": "total", "amount": 8000} in checkout["totals"]
    assert checkout["line_items"][0]["item"]["title"] == "Tea"
    assert "ap2" not in checkout
    assert checkout_jwt.verify_checkout_jwt(jwt_b, profile_b["keys"])["merchant"]["id"] == SHOP_B

    # Each host has its own key: Shop A's checkout does not verify under Shop B's profile.
    assert profile_a["keys"][0]["kid"] != profile_b["keys"][0]["kid"]
    with pytest.raises(Ap2Error) as refused:
        checkout_jwt.verify_checkout_jwt(jwt_a, profile_b["keys"])
    assert refused.value.rule == "checkout.kid"


async def test_profile_serves_public_keys_with_thumbprint_kid(gateway_app: Starlette) -> None:
    async with client(gateway_app) as c:
        profile, jwt = await fetch(c, SHOP_A)
    (key,) = profile["keys"]
    assert "d" not in key
    assert key["kid"] == keys.kid_of(key)
    assert jwt.split(".")[0]  # attached header..payload..signature
    assert profile["ucp"]["version"]


async def test_keys_survive_a_second_process(settings: Settings, gateway_app: Starlette) -> None:
    async with client(gateway_app) as c:
        first, _ = await fetch(c, SHOP_A)
    async with client(create_gateway_app(settings.data_dir)) as c:
        second, jwt = await fetch(c, SHOP_A)
    assert first == second
    checkout_jwt.verify_checkout_jwt(jwt, first["keys"])


async def test_unknown_host_and_bad_lines(gateway_app: Starlette) -> None:
    async with client(gateway_app) as c:
        assert (await c.get("http://other.localhost:8091/.well-known/ucp")).status_code == 404
        bad = {"line_items": [{"item": {"id": "x", "title": "X", "price": 0}, "quantity": 1}]}
        response = await c.post(f"http://{SHOP_A}:8091/checkout-sessions", json=bad)
        assert response.status_code == 400
