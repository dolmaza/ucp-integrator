"""The card page in each state, simulated and real saves, the card return route."""

from collections.abc import Awaitable, Callable
from typing import Any
from urllib.parse import urlencode

import httpx2
import pytest
from fastapi import FastAPI
from sqlalchemy import select

from flitt_ap2_layer.context import AppContext, get_context
from flitt_ap2_layer.db.schema import audit_log, cards
from flitt_ap2_layer.flitt.signature import build_signature
from flitt_ap2_layer.services import cards as card_service

pytestmark = pytest.mark.anyio

SignIn = Callable[..., Awaitable[str]]


async def card_rows(ctx: AppContext) -> list[Any]:
    async with ctx.engines.read.connect() as conn:
        return list(await conn.execute(select(cards).order_by(cards.c.created_at)))


def form_body(fields: dict[str, Any]) -> str:
    return urlencode({k: str(v) for k, v in fields.items()})


async def post_return(app: FastAPI, fields: dict[str, Any]) -> httpx2.Response:
    """Flitt's cross-site browser POST: form-encoded, no session cookie, no CSRF field
    (a fresh client, so no cookie at all)."""
    transport = httpx2.ASGITransport(app=app, raise_app_exceptions=False)
    async with httpx2.AsyncClient(transport=transport, base_url="http://localhost:8090") as c:
        return await c.post(
            "/card/return",
            content=form_body(fields),
            headers={"content-type": "application/x-www-form-urlencoded"},
        )


# -- simulated card mode -------------------------------------------------------------


async def test_no_card_state(client: httpx2.AsyncClient, sign_in: SignIn) -> None:
    await sign_in(client)
    page = await client.get("/card")
    assert page.status_code == 200
    assert "No card saved" in page.text
    assert "Save a card" in page.text
    assert 'http-equiv="refresh"' not in page.text


async def test_simulated_save_is_immediate(
    client: httpx2.AsyncClient, ctx: AppContext, sign_in: SignIn, capsys: Any
) -> None:
    token = await sign_in(client)
    answer = await client.post("/card", data={"csrf_token": token})
    assert answer.status_code == 303
    assert answer.headers["location"] == "/card"
    page = await client.get("/card")
    assert "444455XXXXXX1111" in page.text
    assert '<span class="stamp stamp-void">Simulated</span>' in page.text
    assert "Replace card" in page.text
    assert "Your agent must read its limits again after a card change" in page.text
    assert "Simulated card saved." in page.text
    (row,) = await card_rows(ctx)
    assert row.state == "saved" and row.simulated == 1
    assert row.flitt_order_id == f"sim-{row.id}" and row.id.startswith("card_")
    assert row.rectoken.startswith("sim-")
    assert ctx.health.card_saved is True
    assert row.rectoken not in page.text
    assert row.rectoken not in capsys.readouterr().err


async def test_simulated_replace_expires_the_old_card(
    client: httpx2.AsyncClient, ctx: AppContext, sign_in: SignIn
) -> None:
    token = await sign_in(client)
    await client.post("/card", data={"csrf_token": token})
    await client.post("/card", data={"csrf_token": token})
    old, new = await card_rows(ctx)
    assert (old.state, new.state) == ("expired", "saved")


async def test_simulated_save_goes_to_next(client: httpx2.AsyncClient, sign_in: SignIn) -> None:
    token = await sign_in(client)
    page = await client.get("/card", params={"next": "/limits/lp_1"})
    assert 'name="next" value="/limits/lp_1"' in page.text
    answer = await client.post("/card", data={"csrf_token": token, "next": "/limits/lp_1"})
    assert answer.headers["location"] == "/limits/lp_1"
    evil = await client.post("/card", data={"csrf_token": token, "next": "//evil.example"})
    assert evil.headers["location"] == "/card"


# -- real card mode, Flitt faked -----------------------------------------------------


async def test_real_save_through_the_return_route(
    real_client: httpx2.AsyncClient,
    real_app: FastAPI,
    fake_flitt: Any,
    sign_in: SignIn,
    capsys: Any,
) -> None:
    ctx = get_context(real_app)
    token = await sign_in(real_client)
    assert (
        "Flitt will show a 1.00 GEL hold that is released" in (await real_client.get("/card")).text
    )
    answer = await real_client.post("/card", data={"csrf_token": token})
    assert answer.status_code == 303
    assert answer.headers["location"] == "https://pay.flitt.com/merchants/test/checkout/abc123"
    (row,) = await card_rows(ctx)
    assert row.state == "pending" and row.flitt_order_id.startswith("gaia26-save-")
    path, sent = fake_flitt.calls[0]
    assert path == "/api/checkout/url"
    assert sent["required_rectoken"] == "Y" and sent["verification"] == "Y"
    assert sent["amount"] == 100 and sent["order_id"] == row.flitt_order_id
    assert sent["response_url"] == "http://localhost:8090/card/return"
    assert "server_callback_url" not in sent  # no tunnel configured (D3 row 45)

    # Flitt's browser POST: signed form with every order field, the token included.
    form = fake_flitt.status_fields(row.flitt_order_id)
    back = await post_return(real_app, form)
    assert back.status_code == 303
    assert back.headers["location"] == "/card"
    assert fake_flitt.paths() == ["/api/checkout/url", "/api/status/order_id"]
    (row,) = await card_rows(ctx)
    assert row.state == "saved" and row.simulated == 0
    assert row.rectoken == fake_flitt.status_fields(row.flitt_order_id)["rectoken"]
    assert row.masked_card == "444455XXXXXX1111"
    assert row.rectoken_lifetime == "01.01.2027 00:00:00"
    assert ctx.health.card_saved is True

    page = await real_client.get("/card")
    assert "444455XXXXXX1111" in page.text and "Flitt sandbox" in page.text
    assert "stamp-void" not in page.text
    for body in (answer.text, back.text, page.text):
        assert row.rectoken not in body
    assert row.rectoken not in capsys.readouterr().err
    async with ctx.engines.read.connect() as conn:
        details = [r.detail for r in await conn.execute(select(audit_log.c.detail))]
    assert all(row.rectoken not in d for d in details)


async def test_return_route_is_idempotent(
    real_client: httpx2.AsyncClient, real_app: FastAPI, fake_flitt: Any, sign_in: SignIn
) -> None:
    token = await sign_in(real_client)
    await real_client.post("/card", data={"csrf_token": token})
    (row,) = await card_rows(get_context(real_app))
    form = fake_flitt.status_fields(row.flitt_order_id)
    await post_return(real_app, form)
    await post_return(real_app, form)
    # The card is final after the first: the repeat reads no status.
    assert fake_flitt.paths().count("/api/status/order_id") == 1


async def test_return_with_bad_signature_reads_nothing(
    real_client: httpx2.AsyncClient,
    real_app: FastAPI,
    fake_flitt: Any,
    sign_in: SignIn,
    capsys: Any,
) -> None:
    ctx = get_context(real_app)
    token = await sign_in(real_client)
    await real_client.post("/card", data={"csrf_token": token})
    (row,) = await card_rows(ctx)
    form = fake_flitt.status_fields(row.flitt_order_id)
    form["signature"] = build_signature(form, "not-the-secret")
    back = await post_return(real_app, form)
    assert back.status_code == 303 and back.headers["location"] == "/card"
    assert fake_flitt.paths() == ["/api/checkout/url"]
    assert ctx.health.callbacks_bad_signature == 1
    assert (await card_rows(ctx))[0].state == "pending"
    assert form["rectoken"] not in capsys.readouterr().err


async def test_return_get_without_fields_just_redirects(
    real_client: httpx2.AsyncClient, real_app: FastAPI
) -> None:
    back = await real_client.get("/card/return")
    assert back.status_code == 303 and back.headers["location"] == "/card"
    assert get_context(real_app).health.callbacks_bad_signature == 0


async def test_pending_page_refreshes_and_reads_status(
    real_client: httpx2.AsyncClient, real_app: FastAPI, fake_flitt: Any, sign_in: SignIn
) -> None:
    ctx = get_context(real_app)
    token = await sign_in(real_client)
    await real_client.post("/card", data={"csrf_token": token})
    fake_flitt.order_status = "processing"
    page = await real_client.get("/card")
    assert "Waiting for Flitt" in page.text
    assert '<meta http-equiv="refresh" content="2">' in page.text
    assert (await card_rows(ctx))[0].state == "pending"
    # No return and no callback: the next refresh alone saves the card.
    fake_flitt.order_status = "approved"
    page = await real_client.get("/card")
    assert "Waiting for Flitt" not in page.text and "444455XXXXXX1111" in page.text
    assert (await card_rows(ctx))[0].state == "saved"


async def test_declined_save_becomes_failed(
    real_client: httpx2.AsyncClient, real_app: FastAPI, fake_flitt: Any, sign_in: SignIn
) -> None:
    token = await sign_in(real_client)
    await real_client.post("/card", data={"csrf_token": token})
    (row,) = await card_rows(get_context(real_app))
    fake_flitt.order_status = "declined"
    await post_return(real_app, fake_flitt.status_fields(row.flitt_order_id))
    assert (await card_rows(get_context(real_app)))[0].state == "failed"
    page = await real_client.get("/card")
    assert "Flitt declined the card check." in page.text
    assert "Try again" in page.text


async def test_approved_without_token_becomes_failed(
    real_client: httpx2.AsyncClient, real_app: FastAPI, fake_flitt: Any, sign_in: SignIn
) -> None:
    token = await sign_in(real_client)
    await real_client.post("/card", data={"csrf_token": token})
    fake_flitt.with_token = False
    page = await real_client.get("/card")
    assert "did not return a saved card" in page.text
    assert (await card_rows(get_context(real_app)))[0].state == "failed"


async def test_flitt_refusal_shows_flitts_message(
    real_client: httpx2.AsyncClient, real_app: FastAPI, fake_flitt: Any, sign_in: SignIn
) -> None:
    ctx = get_context(real_app)
    token = await sign_in(real_client)
    fake_flitt.checkout_failure = {
        "response_status": "failure",
        "error_code": 1013,
        "error_message": "Duplicate order_id for merchant",
    }
    answer = await real_client.post("/card", data={"csrf_token": token})
    assert answer.status_code == 303 and answer.headers["location"] == "/card"
    assert (await card_rows(ctx))[0].state == "failed"
    page = await real_client.get("/card")
    assert "Duplicate order_id for merchant (Flitt code 1013)" in page.text
    assert ctx.health.flitt_last_error == "FlittRejected"


async def test_real_save_keeps_next_through_flitt(
    real_client: httpx2.AsyncClient, real_app: FastAPI, fake_flitt: Any, sign_in: SignIn
) -> None:
    token = await sign_in(real_client)
    await real_client.post("/card", data={"csrf_token": token, "next": "/limits/lp_1"})
    (row,) = await card_rows(get_context(real_app))
    await post_return(real_app, fake_flitt.status_fields(row.flitt_order_id))
    page = await real_client.get("/card")
    assert 'href="/limits/lp_1">Continue</a>' in page.text
    assert 'href="/limits/lp_1">Continue</a>' not in (await real_client.get("/card")).text


async def test_stale_pending_card_and_its_expiry(
    real_client: httpx2.AsyncClient,
    real_app: FastAPI,
    fake_flitt: Any,
    sign_in: SignIn,
    clock: Any,
) -> None:
    ctx = get_context(real_app)
    token = await sign_in(real_client)
    await real_client.post("/card", data={"csrf_token": token})
    clock.advance(1800)
    page = await real_client.get("/card")
    assert "not finished in time" in page.text and "Waiting for Flitt" not in page.text
    assert fake_flitt.paths() == ["/api/checkout/url"]  # too old: no status read
    (card_id,) = await card_service.expire_pending_cards(ctx)
    assert (await card_rows(ctx))[0].state == "expired"
    assert card_id == (await card_rows(ctx))[0].id
    assert "not finished in time" in (await real_client.get("/card")).text
