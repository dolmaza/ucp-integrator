"""User door: `/audit` [E, P7, N16l, R11].

Each view checks the whole hash chain with `db.audit.verify_chain` (acceptable up to about
10,000 rows) and shows "Chain verified: yes" or "broken at entry N", then the newest 200
entries, newest first: time, who, what (the action and the ids it carries), result.

The page never prints a secret in full. The audit log should hold none [N16i], but the page
does not rely on it: only the subject and the `*_id` members of `detail` are shown, and any
value that is not a short plain id (a payment token `ap2t_…`, a JWT or SD-JWT, anything
over 64 characters) is cut to its first 8 characters and an ellipsis, as a token appears
in the audit log itself.
"""

import json
import re
from dataclasses import dataclass

from fastapi import APIRouter, Request
from sqlalchemy import select
from starlette.responses import Response

from flitt_ap2_layer.api.auth_user import PageUser, render, to_login
from flitt_ap2_layer.context import AppContext, Ctx
from flitt_ap2_layer.db import audit
from flitt_ap2_layer.db.schema import audit_log
from flitt_ap2_layer.registry import shop_registry
from flitt_ap2_layer.web.filters import short_kid

router = APIRouter()

SHOWN_ROWS = 200
_PLAIN_ID = re.compile(r"[A-Za-z0-9_:\-]{1,64}")
_SECRET_PREFIXES = ("ap2t_", "sim-")


def safe_value(value: object) -> str:
    """A value as the page may print it: a short plain id in full, anything else as its
    first 8 characters and an ellipsis."""
    text = str(value)
    if _PLAIN_ID.fullmatch(text) and not text.startswith(_SECRET_PREFIXES):
        return text
    return text[:8] + "…"


@dataclass(frozen=True)
class Entry:
    seq: int
    at: int
    who: str
    action: str
    ids: tuple[tuple[str, str], ...]
    result: str


def who(ctx: AppContext, actor: str) -> str:
    if actor.startswith("agent:"):
        return short_kid(actor.removeprefix("agent:"))
    if actor.startswith("shop:"):
        shop_id = actor.removeprefix("shop:")
        shop = shop_registry(ctx).by_id(shop_id)
        return shop.name if shop is not None else safe_value(shop_id)
    return {"user": "You", "flitt": "Flitt", "system": "System"}.get(actor, safe_value(actor))


def ids_of(subject: str | None, detail_text: str | None) -> tuple[tuple[str, str], ...]:
    found: list[tuple[str, str]] = []
    if subject:
        found.append(("subject", safe_value(subject)))
    try:
        detail = json.loads(detail_text) if detail_text else {}
    except ValueError:
        detail = {}
    if isinstance(detail, dict):
        for name, value in sorted(detail.items()):
            if (name == "id" or name.endswith("_id")) and isinstance(value, str | int):
                found.append((safe_value(name), safe_value(value)))
    return tuple(found)


@router.get("/audit")
async def audit_page(request: Request, ctx: Ctx, user: PageUser) -> Response:
    if user is None:
        return to_login(request)
    async with ctx.engines.read.connect() as conn:
        check = await audit.verify_chain(conn)
        rows = await conn.execute(
            select(audit_log).order_by(audit_log.c.seq.desc()).limit(SHOWN_ROWS)
        )
        entries = [
            Entry(
                seq=row.seq,
                at=row.at,
                who=who(ctx, row.actor),
                action=row.action,
                ids=ids_of(row.subject, row.detail),
                result=row.decision or "",
            )
            for row in rows
        ]
    return render(ctx, request, "audit.html", {"check": check, "entries": entries})
