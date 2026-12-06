"""The `/demo` page (T22): the decline switch in both states, the modes line, arming and
disarming with CSRF, the audit entry, and the home page's notice while armed."""

import re
from collections.abc import Awaitable, Callable

import httpx2
import pytest
from sqlalchemy import select

from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db.schema import audit_log, flags
from flitt_ap2_layer.services import cards as card_service

pytestmark = pytest.mark.anyio

SignIn = Callable[..., Awaitable[str]]


def section(html: str, section_id: str) -> str:
    found = re.search(rf'<section id="{section_id}">(.*?)</section>', html, re.S)
    assert found is not None, f"no section {section_id}"
    return found.group(1)


async def flag(ctx: AppContext) -> str | None:
    async with ctx.engines.read.connect() as conn:
        return (
            await conn.execute(select(flags.c.value).where(flags.c.name == "decline_next"))
        ).scalar_one_or_none()


async def switch_actions(ctx: AppContext) -> list[str]:
    async with ctx.engines.read.connect() as conn:
        rows = await conn.execute(
            select(audit_log.c.action)
            .where(audit_log.c.action.like("decline_switch_%"))
            .order_by(audit_log.c.seq)
        )
        return [r.action for r in rows]


async def test_without_a_session_redirects_to_login(client: httpx2.AsyncClient) -> None:
    answer = await client.get("/demo")
    assert answer.status_code == 303
    assert answer.headers["location"] == "/login?next=%2Fdemo"


async def test_post_without_a_session_is_refused(client: httpx2.AsyncClient) -> None:
    answer = await client.post("/demo", data={"armed": "1"})
    assert answer.status_code == 401
    assert "Sign in" in answer.text


async def test_off_state_and_modes_line(
    client: httpx2.AsyncClient, ctx: AppContext, sign_in: SignIn
) -> None:
    await sign_in(client)
    html = (await client.get("/demo")).text
    switch = section(html, "decline-switch")
    assert "Decline switch: <strong>off</strong>" in switch
    assert 'name="armed" value="1"' in switch
    line = section(html, "modes")
    assert "Card: none saved" in line
    assert "card mode simulated" in line
    assert "charge mode simulated" in line
    assert "refund mode simulated" in line
    await card_service.start_save(ctx)  # simulated mode: saved at once
    line = section((await client.get("/demo")).text, "modes")
    assert "none saved" not in line and "Simulated" in line


async def test_modes_line_shows_real_modes(
    real_client: httpx2.AsyncClient, sign_in: SignIn
) -> None:
    await sign_in(real_client)
    line = section((await real_client.get("/demo")).text, "modes")
    assert "card mode real" in line and "charge mode simulated" in line


async def test_arm_then_disarm(
    client: httpx2.AsyncClient, ctx: AppContext, sign_in: SignIn
) -> None:
    csrf = await sign_in(client)
    answer = await client.post("/demo", data={"csrf_token": csrf, "armed": "1"})
    assert answer.status_code == 303 and answer.headers["location"] == "/demo"
    assert await flag(ctx) == "1"
    html = (await client.get("/demo")).text
    assert "The next charge will be declined." in html  # flash
    switch = section(html, "decline-switch")
    assert "armed for the next charge" in switch
    assert 'name="armed" value="0"' in switch

    # A second press of the same button changes nothing and writes no audit entry.
    await client.post("/demo", data={"csrf_token": csrf, "armed": "1"})
    assert await flag(ctx) == "1"
    assert await switch_actions(ctx) == ["decline_switch_armed"]

    answer = await client.post("/demo", data={"csrf_token": csrf, "armed": "0"})
    assert answer.status_code == 303
    assert await flag(ctx) == "0"
    html = (await client.get("/demo")).text
    assert "Decline switch is off." in html
    assert "Decline switch: <strong>off</strong>" in html
    assert await switch_actions(ctx) == ["decline_switch_armed", "decline_switch_off"]


async def test_post_without_csrf_is_refused(
    client: httpx2.AsyncClient, ctx: AppContext, sign_in: SignIn
) -> None:
    await sign_in(client)
    answer = await client.post("/demo", data={"armed": "1"})
    assert answer.status_code == 403
    answer = await client.post("/demo", data={"armed": "1", "csrf_token": "wrong"})
    assert answer.status_code == 403
    assert await flag(ctx) is None
    assert await switch_actions(ctx) == []


async def test_home_shows_the_notice_while_armed(
    client: httpx2.AsyncClient, sign_in: SignIn
) -> None:
    csrf = await sign_in(client)
    assert 'id="decline-armed"' not in (await client.get("/")).text
    await client.post("/demo", data={"csrf_token": csrf, "armed": "1"})
    home = (await client.get("/")).text
    assert "The next charge will be declined" in section(home, "decline-armed")
    await client.post("/demo", data={"csrf_token": csrf, "armed": "0"})
    assert 'id="decline-armed"' not in (await client.get("/")).text
