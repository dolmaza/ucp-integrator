"""Stored answers per (scope, key) [R4], used only by `POST /agent/v1/limits/proposals` and
`POST /agent/v1/payment-requests/{id}/release`. Payment requests and refunds rebuild their
answers from their own rows instead.

Use inside the caller's write transaction, so a lookup and the store that follows it are
serialised by `BEGIN IMMEDIATE`:

    async with ctx.engines.write.begin() as conn:
        stored = await idempotency.lookup(conn, scope, key, digest)
        if stored is not None:
            return stored          # replay
        ...                        # do the work
        await idempotency.store(conn, scope, key, digest, 201, body, now=ctx.clock())
"""

import hashlib
import json
from dataclasses import dataclass
from typing import Any, Literal

from sqlalchemy import select
from sqlalchemy.ext.asyncio import AsyncConnection

from flitt_ap2_layer.api import error_codes as ec
from flitt_ap2_layer.api.errors import ApiError
from flitt_ap2_layer.db.schema import idempotency


@dataclass(frozen=True)
class StoredAnswer:
    status_code: int
    body: Any


def scope_for(call: Literal["proposals", "release"], agent_kid: str) -> str:
    """`proposals:<agent_kid>` or `release:<agent_kid>` (D2 row 10)."""
    return f"{call}:{agent_kid}"


def request_hash(path: str, body: bytes) -> str:
    """SHA-256 hex over the request path and the raw body, so one key reused on another
    path (another payment request id) also counts as a different request."""
    return hashlib.sha256(path.encode("utf-8") + b"\n" + body).hexdigest()


async def lookup(conn: AsyncConnection, scope: str, key: str, digest: str) -> StoredAnswer | None:
    """The stored answer for this key, None if there is none.

    Raises `ApiError(422, "idempotency_key_reused")` when the key was used with another
    request hash.
    """
    row = (
        await conn.execute(
            select(idempotency.c.request_hash, idempotency.c.status_code, idempotency.c.response)
            .where(idempotency.c.scope == scope)
            .where(idempotency.c.key == key)
        )
    ).first()
    if row is None:
        return None
    if row.request_hash != digest:
        raise ApiError(
            422, ec.IDEMPOTENCY_KEY_REUSED, message="the key was used for another request"
        )
    return StoredAnswer(int(row.status_code), json.loads(row.response))


async def store(
    conn: AsyncConnection,
    scope: str,
    key: str,
    digest: str,
    status_code: int,
    body: Any,
    *,
    now: int,
) -> None:
    """Store a final answer. A 5xx is never stored [Q5]."""
    if status_code >= 500:
        raise ValueError("a 5xx answer is never stored")
    await conn.execute(
        idempotency.insert().values(
            scope=scope,
            key=key,
            request_hash=digest,
            status_code=status_code,
            response=json.dumps(body, separators=(",", ":")),
            created_at=now,
        )
    )
