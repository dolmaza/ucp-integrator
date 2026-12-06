"""POST /flitt/callback for card-save orders: size bound, signature, storage, status read."""

import json
from collections.abc import AsyncIterator, Callable
from typing import Any

import httpx2
import pytest
from fastapi import FastAPI
from sqlalchemy import select

from flitt_ap2_layer.context import AppContext, get_context
from flitt_ap2_layer.db.schema import audit_log, cards, flitt_events
from flitt_ap2_layer.flitt.signature import build_signature
from flitt_ap2_layer.services import cards as card_service

pytestmark = pytest.mark.anyio

SECRET = "test"
TOKEN = "made-up-rectoken-77aa66bb55cc44dd33ee22ff11"


def signed(fields: dict[str, Any], secret: str = SECRET) -> dict[str, Any]:
    return {**fields, "signature": build_signature(fields, secret)}


def order_fields(order_id: str) -> dict[str, Any]:
    return {
        "order_id": order_id,
        "merchant_id": 1549901,
        "order_status": "approved",
        "response_status": "success",
        "amount": 100,
        "currency": "GEL",
        "masked_card": "444455XXXXXX1111",
        "rectoken": TOKEN,
        "rectoken_lifetime": "01.01.2027 00:00:00",
    }


class FakeFlitt:
    def __init__(self) -> None:
        self.paths: list[str] = []
        self.transport = httpx2.MockTransport(self.handle)

    def handle(self, request: httpx2.Request) -> httpx2.Response:
        sent = json.loads(request.content)["request"]
        self.paths.append(request.url.path)
        if request.url.path == "/api/checkout/url":
            answer: dict[str, Any] = {"response_status": "success", "checkout_url": "https://x/"}
        else:
            answer = signed(order_fields(sent["order_id"]))
        return httpx2.Response(200, json={"response": answer})


@pytest.fixture
def fake() -> FakeFlitt:
    return FakeFlitt()


@pytest.fixture
async def door_app(make_app: Callable[..., Any], make_settings: Any, fake: FakeFlitt) -> FastAPI:
    return await make_app(make_settings(flitt_card_mode="real"), transport=fake.transport)


@pytest.fixture
async def door(door_app: FastAPI) -> AsyncIterator[httpx2.AsyncClient]:
    transport = httpx2.ASGITransport(app=door_app, raise_app_exceptions=False)
    async with httpx2.AsyncClient(transport=transport, base_url="http://localhost:8090") as c:
        yield c


async def events(ctx: AppContext) -> list[Any]:
    async with ctx.engines.read.connect() as conn:
        return list(await conn.execute(select(flitt_events).order_by(flitt_events.c.id)))


async def pending_order(ctx: AppContext) -> str:
    start = await card_service.start_save(ctx)
    async with ctx.engines.read.connect() as conn:
        row = (await conn.execute(select(cards).where(cards.c.id == start.card_id))).one()
    return str(row.flitt_order_id)


async def test_callback_saves_our_pending_card_once(
    door: httpx2.AsyncClient, door_app: FastAPI, fake: FakeFlitt, capsys: Any
) -> None:
    ctx = get_context(door_app)
    order_id = await pending_order(ctx)
    body = signed(order_fields(order_id))
    first = await door.post("/flitt/callback", json=body)
    assert first.status_code == 200
    assert fake.paths == ["/api/checkout/url", "/api/status/order_id"]
    async with ctx.engines.read.connect() as conn:
        card = (await conn.execute(select(cards))).one()
    assert card.state == "saved"
    second = await door.post("/flitt/callback", json=body)
    assert second.status_code == 200
    assert fake.paths.count("/api/status/order_id") == 1  # final: no second read
    stored = await events(ctx)
    assert [(e.order_id, e.signature_ok, e.handled) for e in stored] == [
        (order_id, 1, 1),
        (order_id, 1, 1),
    ]
    assert json.loads(stored[0].body) == body
    for answer in (first, second):
        assert TOKEN not in answer.text
    assert TOKEN not in capsys.readouterr().err


async def test_callback_with_bad_signature_is_ignored(
    door: httpx2.AsyncClient, door_app: FastAPI, fake: FakeFlitt, capsys: Any
) -> None:
    ctx = get_context(door_app)
    order_id = await pending_order(ctx)
    answer = await door.post("/flitt/callback", json=signed(order_fields(order_id), "wrong"))
    assert answer.status_code == 200  # so Flitt stops retrying
    assert fake.paths == ["/api/checkout/url"]
    assert ctx.health.callbacks_bad_signature == 1
    (event,) = await events(ctx)
    assert (event.signature_ok, event.handled) == (0, 0)
    async with ctx.engines.read.connect() as conn:
        actions = [r.action for r in await conn.execute(select(audit_log.c.action))]
        card = (await conn.execute(select(cards))).one()
    assert "flitt_callback_bad_signature" in actions
    assert card.state == "pending"
    log = capsys.readouterr().err
    assert "flitt_callback_bad_signature" in log and TOKEN not in log
    health = (await door.get("/healthz")).json()
    assert health["callbacks_bad_signature"] == 1


async def test_callback_that_is_not_json_counts_as_bad(
    door: httpx2.AsyncClient, door_app: FastAPI
) -> None:
    answer = await door.post("/flitt/callback", content=b"\xff not json")
    assert answer.status_code == 200
    assert get_context(door_app).health.callbacks_bad_signature == 1
    (event,) = await events(get_context(door_app))
    assert event.signature_ok == 0 and event.order_id is None


async def test_oversized_callback_is_refused(
    door: httpx2.AsyncClient, door_app: FastAPI, fake: FakeFlitt
) -> None:
    body = signed({**order_fields("gaia26-save-x"), "additional_info": "a" * (64 * 1024)})
    answer = await door.post("/flitt/callback", json=body)
    assert answer.status_code == 413
    assert answer.json()["error"]["code"] == "request_invalid"
    assert answer.json()["error"]["rule"] == "body.size"
    assert await events(get_context(door_app)) == []
    assert fake.paths == []


async def test_callback_for_an_order_that_is_not_ours_reads_nothing(
    door: httpx2.AsyncClient, door_app: FastAPI, fake: FakeFlitt
) -> None:
    answer = await door.post("/flitt/callback", json=signed(order_fields("gaia26-save-other")))
    assert answer.status_code == 200
    assert fake.paths == []
    (event,) = await events(get_context(door_app))
    assert (event.order_id, event.signature_ok, event.handled) == ("gaia26-save-other", 1, 1)


async def test_callback_in_wrapper_and_as_form(
    door: httpx2.AsyncClient, door_app: FastAPI, fake: FakeFlitt
) -> None:
    ctx = get_context(door_app)
    wrapped = await door.post(
        "/flitt/callback", json={"response": signed(order_fields("gaia26-save-a"))}
    )
    form = {k: str(v) for k, v in order_fields("gaia26-save-b").items()}
    as_form = await door.post("/flitt/callback", data=signed(form))
    assert wrapped.status_code == as_form.status_code == 200
    assert [e.signature_ok for e in await events(ctx)] == [1, 1]
    assert ctx.health.callbacks_bad_signature == 0
