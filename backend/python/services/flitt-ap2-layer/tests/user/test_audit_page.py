"""The audit page `/audit` (T24): chain check on each view, newest 200 rows, no secrets."""

import re
from collections.abc import Awaitable, Callable
from typing import Any

import httpx2
import pytest
from sqlalchemy import update

from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db import audit
from flitt_ap2_layer.db.schema import audit_log

pytestmark = pytest.mark.anyio

SignIn = Callable[..., Awaitable[str]]
TOKEN = "ap2t_0123456789abcdefghijklmnopqrstuvwxyz"


async def append(ctx: AppContext, count: int, **fields: Any) -> None:
    async with ctx.engines.write.begin() as conn:
        for n in range(count):
            values: dict[str, Any] = {
                "actor": "system",
                "action": f"step_{n}",
                "subject": f"pr_{n}",
                "decision": "ok",
            }
            values.update(fields)
            await audit.append(conn, at=ctx.clock(), **values)


async def page(client: httpx2.AsyncClient, sign_in: SignIn) -> str:
    await sign_in(client)
    answer = await client.get("/audit")
    assert answer.status_code == 200
    return answer.text


def shown_seqs(html: str) -> list[int]:
    return [int(n) for n in re.findall(r'<tr id="entry-(\d+)">', html)]


async def test_without_a_session_redirects_to_login(client: httpx2.AsyncClient) -> None:
    answer = await client.get("/audit")
    assert answer.status_code == 303
    assert answer.headers["location"] == "/login?next=%2Faudit"


async def test_intact_chain(client: httpx2.AsyncClient, ctx: AppContext, sign_in: SignIn) -> None:
    await append(ctx, 3)
    html = await page(client, sign_in)
    assert "Chain verified: yes" in html
    assert "broken at entry" not in html
    # sign-in itself writes nothing, so the three entries are the whole log
    assert shown_seqs(html) == [3, 2, 1]
    row = re.search(r'<tr id="entry-2">(.*?)</tr>', html, re.S)
    assert row is not None
    assert "System" in row.group(1) and "step_1" in row.group(1) and "subject: pr_1" in row.group(1)
    assert "6 Dec 2026, 14:15" in row.group(1)


async def test_altered_row_breaks_the_chain_at_that_entry(
    client: httpx2.AsyncClient, ctx: AppContext, sign_in: SignIn
) -> None:
    await append(ctx, 5)
    async with ctx.engines.write.begin() as conn:
        await conn.execute(update(audit_log).where(audit_log.c.seq == 3).values(decision="changed"))
    html = await page(client, sign_in)
    assert "Chain verified: no" in html
    assert "broken at entry 3" in html
    assert "Chain verified: yes" not in html


async def test_only_the_newest_200_rows(
    client: httpx2.AsyncClient, ctx: AppContext, sign_in: SignIn
) -> None:
    await append(ctx, 205)
    html = await page(client, sign_in)
    assert "Chain verified: yes" in html
    assert shown_seqs(html) == list(range(205, 5, -1))


async def test_actor_names(client: httpx2.AsyncClient, ctx: AppContext, sign_in: SignIn) -> None:
    async with ctx.engines.write.begin() as conn:
        for actor in ("user", "flitt", "shop:mock-gateway-a.localhost", "agent:ab12cd34ef56"):
            await audit.append(conn, at=ctx.clock(), actor=actor, action="x")
    html = await page(client, sign_in)
    for name in ("You", "Flitt", "Shop A", "agent key ab12cd34…"):
        assert f"<td>{name}</td>" in html, name


async def test_token_like_values_are_not_printed_in_full(
    client: httpx2.AsyncClient, ctx: AppContext, sign_in: SignIn
) -> None:
    detail = {
        "token_id": TOKEN,
        "card_id": "card_1",
        "rectoken": "made-up-rectoken-value",
        "mandate": "eyJhbGciOiJFUzI1NiJ9.eyJ4IjoxfQ.c2ln~WyJhIl0~",
    }
    await append(ctx, 1, subject=TOKEN, detail=detail)
    html = await page(client, sign_in)
    assert TOKEN not in html
    assert "ap2t_012…" in html
    assert "card_id: card_1" in html
    assert "made-up-rectoken-value" not in html
    assert "eyJhbGciOiJFUzI1NiJ9" not in html
