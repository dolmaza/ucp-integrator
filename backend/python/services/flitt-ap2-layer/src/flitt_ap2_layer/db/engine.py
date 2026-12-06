"""The two engines on one SQLite file [R7], schema creation and the `user_version` check.

- Write engine: `isolation_level=None` on each connection (so the driver never opens its
  own transactions) and `BEGIN IMMEDIATE` emitted at every SQLAlchemy `begin`. Every
  change runs here, through `async with engines.write.begin() as conn:`.
- Read engine: no hook; every GET and every page reads here, so reads never take the
  write lock.
- Both: WAL, `busy_timeout=5000`, `foreign_keys=ON`, `hide_parameters=True`.
"""

from dataclasses import dataclass
from pathlib import Path
from typing import Any

from sqlalchemy import event, text
from sqlalchemy.engine import make_url
from sqlalchemy.ext.asyncio import AsyncConnection, AsyncEngine, create_async_engine

from flitt_ap2_layer.db.schema import SCHEMA_VERSION, metadata

BUSY_TIMEOUT_MS = 5000


@dataclass(frozen=True)
class Engines:
    write: AsyncEngine
    read: AsyncEngine

    async def dispose(self) -> None:
        await self.write.dispose()
        await self.read.dispose()


class SchemaVersionError(Exception):
    """The file's `PRAGMA user_version` is not this code's `SCHEMA_VERSION`."""


def _pragmas(dbapi_connection: Any) -> None:
    cursor = dbapi_connection.cursor()
    cursor.execute("PRAGMA journal_mode=WAL")
    cursor.execute(f"PRAGMA busy_timeout={BUSY_TIMEOUT_MS}")
    cursor.execute("PRAGMA foreign_keys=ON")
    cursor.close()


def make_engines(database_url: str) -> Engines:
    """Create both engines; nothing connects until first use."""
    url = make_url(database_url)
    if url.database and url.database != ":memory:":
        Path(url.database).parent.mkdir(parents=True, exist_ok=True)
    write = create_async_engine(url, hide_parameters=True)
    read = create_async_engine(url, hide_parameters=True)

    @event.listens_for(write.sync_engine, "connect")
    def _write_connect(dbapi_connection: Any, _record: Any) -> None:
        dbapi_connection.isolation_level = None
        _pragmas(dbapi_connection)

    @event.listens_for(write.sync_engine, "begin")
    def _write_begin(conn: Any) -> None:
        conn.exec_driver_sql("BEGIN IMMEDIATE")

    @event.listens_for(read.sync_engine, "connect")
    def _read_connect(dbapi_connection: Any, _record: Any) -> None:
        _pragmas(dbapi_connection)

    return Engines(write=write, read=read)


async def user_version(conn: AsyncConnection) -> int:
    return int((await conn.execute(text("PRAGMA user_version"))).scalar_one())


async def _has_tables(conn: AsyncConnection) -> bool:
    found = await conn.execute(text("SELECT 1 FROM sqlite_master WHERE type='table' LIMIT 1"))
    return found.first() is not None


async def init_schema(engines: Engines) -> None:
    """Create every table and index in an empty file and stamp `user_version`.

    A file that already has tables must carry `SCHEMA_VERSION`; otherwise
    `SchemaVersionError` (the start-up check names the reset command).
    """
    async with engines.write.begin() as conn:
        if await _has_tables(conn):
            found = await user_version(conn)
            if found != SCHEMA_VERSION:
                raise SchemaVersionError(f"user_version {found}, expected {SCHEMA_VERSION}")
            return
        await conn.run_sync(metadata.create_all)
        await conn.execute(text(f"PRAGMA user_version={SCHEMA_VERSION}"))
