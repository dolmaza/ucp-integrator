"""POST /shop/v1/tokens/void: release through the shared function, matched on the shop."""

from collections.abc import Awaitable, Callable
from typing import Any

import httpx2
import pytest
from sqlalchemy import select

from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db.schema import audit_log, mandate_sets, payment_requests, payment_tokens

pytestmark = pytest.mark.anyio

AUTH_A = {"Authorization": "Bearer dev-shop-a-key-not-a-secret"}
AUTH_B = {"Authorization": "Bearer dev-shop-b-key-not-a-secret"}

Ledger = Callable[[AppContext], Awaitable[None]]


async def _void(client: httpx2.AsyncClient, token: str, auth: dict[str, str] = AUTH_A) -> Any:
    return await client.post("/shop/v1/tokens/void", headers=auth, json={"token": token})


async def _rows(ctx: AppContext, issued: Any) -> tuple[Any, Any, Any]:
    async with ctx.engines.read.connect() as conn:
        token = (
            await conn.execute(select(payment_tokens).where(payment_tokens.c.id == issued.token_id))
        ).one()
        ms = (
            await conn.execute(
                select(mandate_sets).where(mandate_sets.c.id == issued.mandate_set_id)
            )
        ).one()
        pr = (
            await conn.execute(
                select(payment_requests).where(payment_requests.c.id == issued.payment_request_id)
            )
        ).one()
    return token, ms, pr


async def test_void_releases_the_token_and_frees_the_budget(
    shop_client: httpx2.AsyncClient, shop_ctx: AppContext, issued: Any, ledger: Ledger, capsys: Any
) -> None:
    answer = await _void(shop_client, issued.token)
    assert answer.status_code == 200
    assert answer.json() == {"token_state": "released"}
    token, ms, pr = await _rows(shop_ctx, issued)
    assert (token.state, token.end_reason, token.token_clear) == (
        "released",
        "voided_by_shop",
        None,
    )
    assert ms.reserved == 0 and pr.live == 0
    async with shop_ctx.engines.read.connect() as conn:
        entry = (
            await conn.execute(select(audit_log).where(audit_log.c.action == "token_released"))
        ).one()
    assert entry.actor == "shop:mock-gateway-a.localhost"
    assert issued.token not in entry.detail
    await ledger(shop_ctx)

    repeat = await _void(shop_client, issued.token)  # harmless
    assert (repeat.status_code, repeat.json()) == (200, {"token_state": "released"})
    _, ms, _ = await _rows(shop_ctx, issued)
    assert ms.reserved == 0
    await ledger(shop_ctx)
    charge = await shop_client.post("/shop/v1/charges", headers=AUTH_A, json=issued.body())
    assert charge.status_code == 409 and charge.json()["error"]["code"] == "token_released"
    assert issued.token not in capsys.readouterr().err


async def test_void_of_another_shops_token_is_404_and_changes_nothing(
    shop_client: httpx2.AsyncClient, shop_ctx: AppContext, issued: Any, ledger: Ledger
) -> None:
    answer = await _void(shop_client, issued.token, AUTH_B)
    assert answer.status_code == 404
    assert answer.json()["error"]["code"] == "not_found"
    token, ms, pr = await _rows(shop_ctx, issued)
    assert (token.state, ms.reserved, pr.live) == ("issued", issued.amount, 1)
    await ledger(shop_ctx)


async def test_void_of_an_unknown_token_is_404(
    shop_client: httpx2.AsyncClient, shop_ctx: AppContext, ledger: Ledger
) -> None:
    answer = await _void(shop_client, "ap2t_never-issued")
    assert answer.status_code == 404
    assert answer.json()["error"]["code"] == "not_found"
    await ledger(shop_ctx)


async def test_void_of_a_redeemed_token_is_409(
    shop_client: httpx2.AsyncClient, shop_ctx: AppContext, issued: Any, ledger: Ledger
) -> None:
    charged = await shop_client.post("/shop/v1/charges", headers=AUTH_A, json=issued.body())
    assert charged.status_code == 200
    answer = await _void(shop_client, issued.token)
    assert answer.status_code == 409
    assert answer.json()["error"]["code"] == "token_not_releasable"
    assert answer.json()["token_state"] == "redeemed"
    _, ms, _ = await _rows(shop_ctx, issued)
    assert (ms.reserved, ms.spent) == (0, issued.amount)
    await ledger(shop_ctx)


async def test_void_of_an_expired_token_is_409(
    shop_client: httpx2.AsyncClient, shop_ctx: AppContext, issued: Any, clock: Any, ledger: Ledger
) -> None:
    clock.advance(601)
    answer = await _void(shop_client, issued.token)
    assert answer.status_code == 409
    assert answer.json()["token_state"] == "expired"
    token, ms, _ = await _rows(shop_ctx, issued)
    assert (token.state, ms.reserved) == ("expired", 0)
    await ledger(shop_ctx)


async def test_void_needs_the_shop_key_and_a_token(
    shop_client: httpx2.AsyncClient, issued: Any
) -> None:
    no_key = await shop_client.post("/shop/v1/tokens/void", json={"token": issued.token})
    assert no_key.status_code == 401
    assert no_key.json()["error"]["code"] == "shop_key_invalid"
    bad = await shop_client.post("/shop/v1/tokens/void", headers=AUTH_A, json={})
    assert bad.status_code == 422
    assert bad.json()["error"]["code"] == "request_invalid"
