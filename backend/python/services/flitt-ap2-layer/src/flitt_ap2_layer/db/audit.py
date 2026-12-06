"""The hash-chained audit log (part 02, section 10).

`hash` = base64url SHA-256 of `prev_hash` + JCS (RFC 8785) of the row without `hash`. The
first row's `prev_hash` is 64 zeros (D2 row 11). An append runs inside the caller's write
transaction (`BEGIN IMMEDIATE`), which orders the appends and commits the entry together
with the change it records. `detail` must never hold a secret: a token appears as its
first 8 characters [N16i].
"""

import json
from collections.abc import Mapping
from dataclasses import dataclass
from typing import Any

import jcs
from sqlalchemy import select
from sqlalchemy.ext.asyncio import AsyncConnection

from ap2_mandates.hashing import sha256_b64url
from flitt_ap2_layer.db.schema import GENESIS_HASH, audit_log

ACTOR_USER = "user"
ACTOR_FLITT = "flitt"
ACTOR_SYSTEM = "system"


def agent_actor(kid: str) -> str:
    return f"agent:{kid}"


def shop_actor(shop_id: str) -> str:
    return f"shop:{shop_id}"


def row_hash(row: Mapping[str, Any]) -> str:
    """The hash of a row given without `hash` (and with `detail` as a JSON value)."""
    canonical: bytes = jcs.canonicalize(dict(row))
    return sha256_b64url(row["prev_hash"].encode("ascii") + canonical)


async def append(
    conn: AsyncConnection,
    *,
    at: int,
    actor: str,
    action: str,
    subject: str | None = None,
    decision: str | None = None,
    detail: Mapping[str, Any] | None = None,
) -> int:
    """Append one entry in the caller's open write transaction and return its `seq`."""
    if not conn.in_transaction():
        raise RuntimeError("audit.append must run inside a write transaction")
    last = (
        await conn.execute(
            select(audit_log.c.seq, audit_log.c.hash).order_by(audit_log.c.seq.desc()).limit(1)
        )
    ).first()
    seq = 1 if last is None else int(last.seq) + 1
    prev_hash = GENESIS_HASH if last is None else str(last.hash)
    row: dict[str, Any] = {
        "seq": seq,
        "at": at,
        "actor": actor,
        "action": action,
        "subject": subject,
        "decision": decision,
        "detail": dict(detail or {}),
        "prev_hash": prev_hash,
    }
    stored = {**row, "detail": jcs.canonicalize(row["detail"]).decode("utf-8")}
    await conn.execute(audit_log.insert().values(**stored, hash=row_hash(row)))
    return seq


@dataclass(frozen=True)
class ChainCheck:
    ok: bool
    count: int
    broken_at: int | None = None  # the `seq` of the first entry that does not verify


async def verify_chain(conn: AsyncConnection) -> ChainCheck:
    """Check the whole chain, oldest first. Use the read engine."""
    rows = await conn.execute(select(audit_log).order_by(audit_log.c.seq))
    prev_hash = GENESIS_HASH
    count = 0
    for stored in rows.mappings():
        count += 1
        row = {name: stored[name] for name in stored.keys() if name != "hash"}
        try:
            row["detail"] = json.loads(row["detail"])
        except ValueError:
            return ChainCheck(False, count, int(stored["seq"]))
        if row["prev_hash"] != prev_hash or row_hash(row) != stored["hash"]:
            return ChainCheck(False, count, int(stored["seq"]))
        prev_hash = str(stored["hash"])
    return ChainCheck(True, count)
