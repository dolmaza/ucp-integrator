"""One SQLite file for the whole gateway, through the standard library."""

import sqlite3
from pathlib import Path

SCHEMA_VERSION = 3

SCHEMA = """
CREATE TABLE IF NOT EXISTS users (
    id TEXT PRIMARY KEY,
    email_lookup TEXT NOT NULL UNIQUE,
    email_enc BLOB NOT NULL,
    password_hash TEXT NOT NULL,
    created_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS connector_tokens (
    token_hash TEXT PRIMARY KEY,
    user_id TEXT NOT NULL REFERENCES users(id),
    created_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS addresses (
    id TEXT PRIMARY KEY,
    user_id TEXT NOT NULL REFERENCES users(id),
    label TEXT NOT NULL,
    details_enc BLOB NOT NULL,
    is_default INTEGER NOT NULL DEFAULT 0,
    UNIQUE (user_id, label)
);
CREATE TABLE IF NOT EXISTS cards (
    id TEXT PRIMARY KEY,
    user_id TEXT NOT NULL REFERENCES users(id),
    label TEXT NOT NULL,
    brand TEXT NOT NULL,
    last4 TEXT NOT NULL,
    token_enc BLOB NOT NULL,
    is_default INTEGER NOT NULL DEFAULT 0,
    UNIQUE (user_id, label)
);
CREATE TABLE IF NOT EXISTS sessions (
    id TEXT PRIMARY KEY,
    user_id TEXT NOT NULL REFERENCES users(id),
    expires_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS seen_ids (
    user_id TEXT NOT NULL,
    kind TEXT NOT NULL,
    value TEXT NOT NULL,
    PRIMARY KEY (user_id, kind, value)
);
CREATE TABLE IF NOT EXISTS offers (
    id TEXT PRIMARY KEY,
    user_id TEXT NOT NULL REFERENCES users(id),
    address_label TEXT NOT NULL,
    card_label TEXT NOT NULL,
    status TEXT NOT NULL,
    dropped TEXT NOT NULL,
    created_at TEXT NOT NULL,
    decided_at TEXT
);
CREATE TABLE IF NOT EXISTS offer_options (
    offer_id TEXT NOT NULL REFERENCES offers(id),
    idx INTEGER NOT NULL,
    checkout_id TEXT NOT NULL,
    why TEXT NOT NULL,
    view TEXT NOT NULL,
    total INTEGER NOT NULL,
    currency TEXT NOT NULL,
    checkout_hash TEXT NOT NULL,
    token_hash TEXT,
    status TEXT NOT NULL,
    PRIMARY KEY (offer_id, idx)
);
CREATE TABLE IF NOT EXISTS purchases (
    id TEXT PRIMARY KEY,
    user_id TEXT NOT NULL REFERENCES users(id),
    offer_id TEXT NOT NULL,
    option_idx INTEGER NOT NULL,
    checkout_id TEXT NOT NULL,
    card_label TEXT,
    status TEXT NOT NULL,
    reason TEXT,
    total INTEGER,
    currency TEXT,
    order_id TEXT,
    order_label TEXT,
    order_url TEXT,
    continue_url TEXT,
    created_at TEXT NOT NULL,
    updated_at TEXT NOT NULL
);
"""


MIGRATION_V2_TO_V3 = """
DROP TRIGGER IF EXISTS events_no_update;
DROP TRIGGER IF EXISTS events_no_delete;
DROP TABLE IF EXISTS events;
DROP TABLE IF EXISTS psp_tokens;
DROP TABLE IF EXISTS payments;
DROP TABLE IF EXISTS purchases;
DROP TABLE IF EXISTS offer_options;
DROP TABLE IF EXISTS offers;
DROP TABLE IF EXISTS briefs;
DROP TABLE IF EXISTS mandates;
DROP TABLE IF EXISTS seen_ids;
"""


def connect(data_dir: Path) -> sqlite3.Connection:
    data_dir.mkdir(parents=True, exist_ok=True)
    connection = sqlite3.connect(data_dir / "gateway.sqlite3", check_same_thread=False, isolation_level=None)
    connection.row_factory = sqlite3.Row
    connection.execute("PRAGMA journal_mode=WAL")
    connection.execute("PRAGMA foreign_keys=ON")
    version = connection.execute("PRAGMA user_version").fetchone()[0]
    if version == 2 and _has_tables(connection):
        connection.executescript(f"BEGIN;\n{MIGRATION_V2_TO_V3}\n{SCHEMA}\nPRAGMA user_version = {SCHEMA_VERSION};\nCOMMIT;")
        return connection
    if version < SCHEMA_VERSION and _has_tables(connection):
        raise RuntimeError(f"{data_dir / 'gateway.sqlite3'} has an older schema; move it aside to start fresh")
    connection.executescript(SCHEMA)
    connection.execute(f"PRAGMA user_version = {SCHEMA_VERSION}")
    return connection


def _has_tables(connection: sqlite3.Connection) -> bool:
    return connection.execute("SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'users'").fetchone() is not None
