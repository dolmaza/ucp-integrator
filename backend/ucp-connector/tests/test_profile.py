"""Seam 3: the platform over HTTP. Our UCP agent profile at /.well-known/ucp."""

from fastapi.testclient import TestClient

from conftest import make_settings
from gateway.app import create_app
from gateway.signing import jwk_thumbprint


def settings(tmp_path):
    return make_settings(tmp_path)


def test_profile_declares_shopping_over_rest_and_publishes_the_signing_key(tmp_path):
    response = TestClient(create_app(settings(tmp_path))).get("/.well-known/ucp", follow_redirects=False)

    assert response.status_code == 200
    assert response.headers["cache-control"] == "public, max-age=300"
    profile = response.json()
    ucp = profile["ucp"]
    assert ucp["version"] == "2026-08-25"
    assert ucp["services"]["dev.ucp.shopping"][0]["transport"] == "rest"
    assert ucp["payment_handlers"] == {}
    assert set(ucp["capabilities"]) == {
        "dev.ucp.shopping.catalog.search",
        "dev.ucp.shopping.catalog.lookup",
        "dev.ucp.shopping.checkout",
        "dev.ucp.shopping.fulfillment",
        "dev.ucp.shopping.discount",
        "dev.ucp.shopping.order",
    }
    for declarations in ucp["capabilities"].values():
        assert declarations[0]["version"] == "2026-08-25"
        assert declarations[0]["schema"].startswith("https://ucp.dev/2026-08-25/")
    [key] = profile["keys"]
    assert "d" not in key
    assert key["kid"] == jwk_thumbprint(key)


def test_the_signing_key_survives_a_restart(tmp_path):
    first = TestClient(create_app(settings(tmp_path))).get("/.well-known/ucp").json()["keys"][0]["kid"]
    second = TestClient(create_app(settings(tmp_path))).get("/.well-known/ucp").json()["keys"][0]["kid"]

    assert first == second
