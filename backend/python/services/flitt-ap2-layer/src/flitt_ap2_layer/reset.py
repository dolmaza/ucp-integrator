"""Demo reset: `python -m flitt_ap2_layer.reset --yes` and `--schema --yes` (part 02, section 11).

Run it while the service is stopped [N6]:

    docker compose stop ap2-layer && docker compose run --rm ap2-layer \
        python -m flitt_ap2_layer.reset --yes && docker compose start ap2-layer

Both modes refuse without `--yes` and while `http://ap2-layer:8090/healthz` answers, then
copy the database with the SQLite backup API (complete under WAL) to
`ap2-layer.db.bak-<time>` beside it [Q10, R11].

- `--yes` deletes, in one write transaction, the proposals, mandate sets, payment requests,
  tokens, payments, refunds, stored idempotent answers, flags, `flitt_events` and the card
  rows that are not `saved` (D2 row 44), and appends `demo_reset` in the same transaction.
  The keys, the saved card and the audit log stay.
- `--schema --yes` builds a new file with the current schema, carries the saved card and
  every audit row into it (the columns that exist in both files, by name; D2 row 45),
  appends `schema_reset`, and puts the new file in place of the old one. `keys/` is not
  touched.

The backup and the read of the old rows use stdlib `sqlite3`, because the backup API is
only there. Everything written to the database goes through the project's own write engine
(`make_engines`, `init_schema`, `audit.append`), so the schema, `BEGIN IMMEDIATE` and the
audit hash are exactly the service's. Output is a few plain lines; a refusal is one stderr
line naming the next command, with exit status 2. No line holds a card token or a secret.
"""

import argparse
import asyncio
import os
import sqlite3
import sys
import time
from collections.abc import Callable, Sequence
from dataclasses import dataclass
from datetime import UTC, datetime
from pathlib import Path
from typing import Any, NoReturn

import httpx2
from sqlalchemy import Table, delete, func, select, text
from sqlalchemy.dialects import sqlite
from sqlalchemy.engine import make_url

from flitt_ap2_layer.db import audit
from flitt_ap2_layer.db.engine import init_schema, make_engines
from flitt_ap2_layer.db.schema import (
    SCHEMA_VERSION,
    audit_log,
    cards,
    flags,
    flitt_events,
    idempotency,
    mandate_sets,
    payment_requests,
    payment_tokens,
    payments,
    proposals,
    refunds,
)
from flitt_ap2_layer.settings import Settings

HEALTH_URL = "http://ap2-layer:8090/healthz"
PROBE_TIMEOUT_SECONDS = 2.0  # part 02, section 12
EXIT_OK = 0
EXIT_FAILED = 1
EXIT_REFUSED = 2

COMMAND = "python -m flitt_ap2_layer.reset"
STOP_COMMAND = "docker compose stop ap2-layer"

# Deleted by `--yes`, with the words the output uses. Cards are handled apart (not `saved`).
CLEARED: tuple[tuple[Table, str], ...] = (
    (proposals, "proposals"),
    (mandate_sets, "mandate sets"),
    (payment_requests, "payment requests"),
    (payment_tokens, "tokens"),
    (payments, "payments"),
    (refunds, "refunds"),
    (idempotency, "stored idempotent answers"),
    (flags, "flags"),
    (flitt_events, "Flitt events"),
)


class Refusal(Exception):
    """One stderr line, exit status 2."""


class _Parser(argparse.ArgumentParser):
    def error(self, message: str) -> NoReturn:
        raise Refusal(f"{message}; run `{COMMAND} --yes` or `{COMMAND} --schema --yes`")


def _parser() -> _Parser:
    parser = _Parser(
        prog=COMMAND, description="Reset the demo data (run with the service stopped)."
    )
    parser.add_argument("--yes", action="store_true", help="really do it")
    parser.add_argument(
        "--schema",
        action="store_true",
        help="recreate the database file with the current schema",
    )
    return parser


def service_answers(
    url: str = HEALTH_URL, *, transport: httpx2.BaseTransport | None = None
) -> bool:
    """True when the service answers its health URL at all (any status) within 2 s.

    A name that does not resolve, a refused connection or a timeout count as stopped.
    """
    try:
        with httpx2.Client(transport=transport, timeout=PROBE_TIMEOUT_SECONDS) as client:
            client.get(url)
    except httpx2.TransportError:
        return False
    return True


def database_path(settings: Settings) -> Path:
    database = make_url(settings.database_url).database
    if not database or database == ":memory:":
        raise Refusal("DATABASE_URL does not name a database file; unset it to use DATA_DIR")
    path = Path(database)
    if not path.is_file():
        raise Refusal(
            f"no database file at {path}; check DATA_DIR (the service creates the file at start)"
        )
    return path


def _sidecars(path: Path) -> list[Path]:
    return [path.with_name(path.name + suffix) for suffix in ("-wal", "-shm", "-journal")]


def _remove(path: Path) -> None:
    for item in (path, *_sidecars(path)):
        item.unlink(missing_ok=True)


def backup(path: Path, now: datetime) -> Path:
    """Copy the database with the SQLite backup API to `<name>.bak-<UTC time>` beside it.

    The backup API reads through the WAL, so writes not yet checkpointed are in the copy.
    """
    stamp = now.astimezone(UTC).strftime("%Y%m%dT%H%M%SZ")
    target = path.with_name(f"{path.name}.bak-{stamp}")
    n = 1
    while target.exists():  # a second reset within the same second
        n += 1
        target = path.with_name(f"{path.name}.bak-{stamp}-{n}")
    source = sqlite3.connect(path)
    try:
        copy = sqlite3.connect(target)
        try:
            source.backup(copy)
        finally:
            copy.close()
    finally:
        source.close()
    return target


def _user_version(path: Path) -> tuple[int, bool]:
    """The file's `user_version`, and whether it has any table."""
    conn = sqlite3.connect(path)
    try:
        version = int(conn.execute("PRAGMA user_version").fetchone()[0])
        has_tables = (
            conn.execute("SELECT 1 FROM sqlite_master WHERE type='table' LIMIT 1").fetchone()
            is not None
        )
    finally:
        conn.close()
    return version, has_tables


@dataclass(frozen=True)
class Carried:
    old_version: int
    cards: list[dict[str, Any]]
    audit_rows: list[dict[str, Any]]


def _read_rows(
    conn: sqlite3.Connection, table: Table, *, saved_only: bool = False
) -> list[dict[str, Any]]:
    """Rows of `table` in the old file, only the columns that exist in both files (D2 row 45)."""
    old_columns = {
        row[0] for row in conn.execute("SELECT name FROM pragma_table_info(?)", (table.name,))
    }
    columns = [c for c in table.columns if c.name in old_columns]
    if not columns or (saved_only and "state" not in old_columns):
        return []
    query = select(*columns)
    if saved_only:
        query = query.where(table.c.state == "saved")
    if "seq" in old_columns:
        query = query.order_by(table.c.seq)
    sql = str(query.compile(dialect=sqlite.dialect(), compile_kwargs={"literal_binds": True}))
    names = [c.name for c in columns]
    return [dict(zip(names, row, strict=True)) for row in conn.execute(sql)]


def read_carried(path: Path) -> Carried:
    """The saved card and every audit row of the old file."""
    conn = sqlite3.connect(path)
    try:
        version = int(conn.execute("PRAGMA user_version").fetchone()[0])
        saved = _read_rows(conn, cards, saved_only=True)
        rows = _read_rows(conn, audit_log)
    finally:
        conn.close()
    return Carried(version, saved, rows)


async def _demo_reset(path: Path, backup_name: str, at: int) -> tuple[dict[str, int], str, int]:
    """Delete the demo rows and append `demo_reset`, all in one write transaction.

    Returns the deleted counts by label, a line naming what was kept, and the new entry's `seq`.
    """
    engines = make_engines(f"sqlite+aiosqlite:///{path}")
    try:
        async with engines.write.begin() as conn:
            # proposals and mandate sets point at each other: check keys at commit.
            await conn.execute(text("PRAGMA defer_foreign_keys=ON"))
            deleted: dict[str, int] = {}
            for table, label in CLEARED:
                deleted[label] = (await conn.execute(delete(table))).rowcount
            deleted["cards not saved"] = (
                await conn.execute(delete(cards).where(cards.c.state != "saved"))
            ).rowcount
            saved = (await conn.execute(select(func.count()).select_from(cards))).scalar_one()
            rows = (await conn.execute(select(func.count()).select_from(audit_log))).scalar_one()
            card = "the saved card" if saved else "no saved card"
            kept = f"keys/, {card}, {rows} audit rows"
            seq = await audit.append(
                conn,
                at=at,
                actor=audit.ACTOR_SYSTEM,
                action="demo_reset",
                detail={"backup": backup_name, "deleted": deleted},
            )
    finally:
        await engines.dispose()
    return deleted, kept, seq


async def _build_new_file(new_path: Path, carried: Carried, backup_name: str, at: int) -> int:
    """Create `new_path` with the current schema, insert the carried rows and append
    `schema_reset`; return the new entry's `seq`."""
    engines = make_engines(f"sqlite+aiosqlite:///{new_path}")
    try:
        await init_schema(engines)
        async with engines.write.begin() as conn:
            for row in carried.cards:
                await conn.execute(cards.insert().values(**row))
            for row in carried.audit_rows:
                await conn.execute(audit_log.insert().values(**row))
            seq = await audit.append(
                conn,
                at=at,
                actor=audit.ACTOR_SYSTEM,
                action="schema_reset",
                detail={
                    "backup": backup_name,
                    "from_version": carried.old_version,
                    "to_version": SCHEMA_VERSION,
                    "carried": {"cards": len(carried.cards), "audit_rows": len(carried.audit_rows)},
                },
            )
    finally:
        await engines.dispose()
    # Fold the WAL into the file, so nothing but the file itself has to move.
    conn = sqlite3.connect(new_path)
    try:
        conn.execute("PRAGMA journal_mode=DELETE")
    finally:
        conn.close()
    return seq


def _schema_reset(path: Path, backup_name: str, at: int) -> tuple[Carried, int]:
    carried = read_carried(path)
    new_path = path.with_name(path.name + ".new")
    _remove(new_path)
    try:
        seq = asyncio.run(_build_new_file(new_path, carried, backup_name, at))
    except BaseException:
        _remove(new_path)
        raise
    # A stale WAL beside the new file would be replayed into it: drop the old one first.
    for item in _sidecars(path):
        item.unlink(missing_ok=True)
    os.replace(new_path, path)
    return carried, seq


def run(
    argv: Sequence[str] | None = None,
    *,
    settings: Settings | None = None,
    probe: Callable[[], bool] = service_answers,
) -> int:
    """The command; returns the exit status. Raises `Refusal` for a refusal."""
    args = _parser().parse_args(argv)
    mode = f"{COMMAND} --schema --yes" if args.schema else f"{COMMAND} --yes"
    if not args.yes:
        raise Refusal(f"nothing was changed without --yes; run `{mode}`")
    if probe():
        raise Refusal(
            f"the service still answers at {HEALTH_URL}; run `{STOP_COMMAND}`, then `{mode}`"
        )
    path = database_path(settings or Settings())
    try:
        version, has_tables = _user_version(path)
    except sqlite3.DatabaseError:
        raise Refusal(
            f"{path} cannot be read as SQLite; move it away and start the service "
            "to create a new one"
        ) from None
    if not args.schema and (not has_tables or version != SCHEMA_VERSION):
        raise Refusal(
            f"the database schema number ({version}) is not the code's ({SCHEMA_VERSION}); "
            f"run `{COMMAND} --schema --yes`"
        )

    now = datetime.now(UTC)
    at = int(time.time())
    copy = backup(path, now)
    print(f"backup: {copy}")
    if args.schema:
        carried, seq = _schema_reset(path, copy.name, at)
        card = "the saved card" if carried.cards else "no saved card"
        print(f"recreated: {path} with schema number {SCHEMA_VERSION}")
        print(f"carried: {card}, {len(carried.audit_rows)} audit rows; keys/ untouched")
        print(f"audit: appended schema_reset (entry {seq})")
    else:
        deleted, kept, seq = asyncio.run(_demo_reset(path, copy.name, at))
        print("deleted: " + ", ".join(f"{label} {n}" for label, n in deleted.items()))
        print(f"kept: {kept}")
        print(f"audit: appended demo_reset (entry {seq})")
    return EXIT_OK


def main(
    argv: Sequence[str] | None = None,
    *,
    settings: Settings | None = None,
    probe: Callable[[], bool] = service_answers,
) -> int:
    """`run`, with each refusal or failure as one stderr line and an exit status."""
    try:
        return run(argv, settings=settings, probe=probe)
    except Refusal as refusal:
        print(f"reset: refused: {refusal}", file=sys.stderr)
        return EXIT_REFUSED
    except Exception as exc:  # the class name only: a message could carry a value
        print(
            f"reset: failed ({type(exc).__name__}); the backup beside the database is complete, "
            "restore it by copying it over the database file if needed",
            file=sys.stderr,
        )
        return EXIT_FAILED


if __name__ == "__main__":
    sys.exit(main())
