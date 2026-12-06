"""GET /agent/v1/shops: the registry's shops, unsigned (part 03, 2.2)."""

from collections.abc import Callable

import httpx2
import pytest

from ap2_mandates.keys import Jwk

pytestmark = pytest.mark.anyio


async def test_shops_lists_the_registry_unsigned(
    make_agent_client: Callable[[Jwk | None], httpx2.AsyncClient],
) -> None:
    response = await make_agent_client(None).get("/agent/v1/shops")
    assert response.status_code == 200
    assert response.json() == {
        "shops": [
            {
                "id": "mock-gateway-a.localhost",
                "name": "Shop A",
                "website": "http://mock-gateway-a.localhost:8091",
                "gateway_url": "http://mock-gateway-a.localhost:8091",
            }
        ]
    }


async def test_shops_also_answers_a_signed_agent(agent_client: httpx2.AsyncClient) -> None:
    response = await agent_client.get("/agent/v1/shops")
    assert response.status_code == 200
    assert [shop["id"] for shop in response.json()["shops"]] == ["mock-gateway-a.localhost"]
