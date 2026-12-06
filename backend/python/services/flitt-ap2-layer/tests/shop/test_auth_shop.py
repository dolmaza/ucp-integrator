"""Shop-door authentication: Bearer shop key to registry shop, 401 otherwise."""

import httpx2
import pytest

pytestmark = pytest.mark.anyio

KEY_A = "dev-shop-a-key-not-a-secret"


@pytest.mark.parametrize(
    "header",
    [
        None,
        "",
        "Bearer",
        "Bearer ",
        f"Basic {KEY_A}",
        "Bearer not-a-registered-key",
        f"Bearer {KEY_A}x",
    ],
)
async def test_bad_or_missing_key_is_401(
    shop_client: httpx2.AsyncClient, header: str | None
) -> None:
    headers = {} if header is None else {"Authorization": header}
    answer = await shop_client.get("/shop/v1/payments/pay_x", headers=headers)
    assert answer.status_code == 401
    error = answer.json()["error"]
    assert error["code"] == "shop_key_invalid"
    assert error["side_effects"] == "none"
    assert KEY_A not in answer.text
    assert answer.headers["X-Request-Id"] == error["request_id"]


async def test_key_is_checked_before_the_body(shop_client: httpx2.AsyncClient) -> None:
    answer = await shop_client.post("/shop/v1/charges", json={})
    assert answer.status_code == 401
    assert answer.json()["error"]["code"] == "shop_key_invalid"


@pytest.mark.parametrize("scheme", ["Bearer", "bearer", "BEARER"])
async def test_registered_key_passes(shop_client: httpx2.AsyncClient, scheme: str) -> None:
    answer = await shop_client.get(
        "/shop/v1/payments/pay_unknown", headers={"Authorization": f"{scheme} {KEY_A}"}
    )
    # Authenticated: the unknown payment is a 404, not a 401.
    assert answer.status_code == 404
    assert answer.json()["error"]["code"] == "not_found"


async def test_each_key_is_its_own_shop(shop_client: httpx2.AsyncClient) -> None:
    key_b = "dev-shop-b-key-not-a-secret"
    answer = await shop_client.post(
        "/shop/v1/charges",
        headers={"Authorization": f"Bearer {key_b}"},
        json={
            "token": "ap2t_none",
            "checkout_hash": "h",
            "amount": 1,
            "currency": "GEL",
            "shop_order_ref": "o",
        },
    )
    assert answer.status_code == 404
    assert answer.json()["error"]["code"] == "token_unknown"
