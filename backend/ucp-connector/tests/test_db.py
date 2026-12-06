"""Schema v2 → v3 migration preserves accounts and vault data while dropping removed tables."""

import base64
import sqlite3
from pathlib import Path

import pytest

from gateway.db import SCHEMA_VERSION, connect
from gateway.vault import Vault

V2_SCHEMA = """
CREATE TABLE users (
    id TEXT PRIMARY KEY,
    email_lookup TEXT NOT NULL UNIQUE,
    email_enc BLOB NOT NULL,
    password_hash TEXT NOT NULL,
    created_at TEXT NOT NULL
);
CREATE TABLE connector_tokens (
    token_hash TEXT PRIMARY KEY,
    user_id TEXT NOT NULL REFERENCES users(id),
    created_at TEXT NOT NULL
);
CREATE TABLE addresses (
    id TEXT PRIMARY KEY,
    user_id TEXT NOT NULL REFERENCES users(id),
    label TEXT NOT NULL,
    details_enc BLOB NOT NULL,
    is_default INTEGER NOT NULL DEFAULT 0,
    UNIQUE (user_id, label)
);
CREATE TABLE cards (
    id TEXT PRIMARY KEY,
    user_id TEXT NOT NULL REFERENCES users(id),
    label TEXT NOT NULL,
    brand TEXT NOT NULL,
    last4 TEXT NOT NULL,
    token_enc BLOB NOT NULL,
    is_default INTEGER NOT NULL DEFAULT 0,
    UNIQUE (user_id, label)
);
CREATE TABLE mandates (
    id TEXT PRIMARY KEY,
    user_id TEXT NOT NULL REFERENCES users(id),
    total_budget INTEGER NOT NULL,
    per_purchase_cap INTEGER NOT NULL,
    allowed_categories TEXT NOT NULL,
    expires_at TEXT NOT NULL,
    created_at TEXT NOT NULL,
    active INTEGER NOT NULL DEFAULT 1
);
CREATE TABLE sessions (
    id TEXT PRIMARY KEY,
    user_id TEXT NOT NULL REFERENCES users(id),
    expires_at TEXT NOT NULL
);
CREATE TABLE seen_ids (
    user_id TEXT NOT NULL,
    kind TEXT NOT NULL,
    value TEXT NOT NULL,
    categories TEXT,
    PRIMARY KEY (user_id, kind, value)
);
CREATE TABLE briefs (
    id TEXT PRIMARY KEY,
    user_id TEXT NOT NULL REFERENCES users(id),
    description TEXT NOT NULL,
    details TEXT NOT NULL,
    budget INTEGER NOT NULL,
    quantity INTEGER NOT NULL,
    address_label TEXT NOT NULL,
    card_label TEXT NOT NULL,
    created_at TEXT NOT NULL
);
CREATE TABLE offers (
    id TEXT PRIMARY KEY,
    user_id TEXT NOT NULL REFERENCES users(id),
    brief_id TEXT NOT NULL REFERENCES briefs(id),
    status TEXT NOT NULL,
    dropped TEXT NOT NULL,
    created_at TEXT NOT NULL,
    decided_at TEXT
);
CREATE TABLE offer_options (
    offer_id TEXT NOT NULL REFERENCES offers(id),
    idx INTEGER NOT NULL,
    merchant TEXT NOT NULL,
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
CREATE TABLE purchases (
    id TEXT PRIMARY KEY,
    user_id TEXT NOT NULL REFERENCES users(id),
    offer_id TEXT NOT NULL,
    option_idx INTEGER NOT NULL,
    merchant TEXT NOT NULL,
    checkout_id TEXT NOT NULL,
    mandate_id TEXT,
    card_label TEXT,
    status TEXT NOT NULL,
    reason TEXT,
    total INTEGER,
    currency TEXT,
    payment_id TEXT,
    continue_url TEXT,
    created_at TEXT NOT NULL,
    updated_at TEXT NOT NULL
);
CREATE TABLE payments (
    id TEXT PRIMARY KEY,
    idempotency_key TEXT NOT NULL UNIQUE,
    card_token TEXT NOT NULL,
    amount INTEGER NOT NULL,
    currency TEXT NOT NULL,
    status TEXT NOT NULL,
    reason TEXT,
    attempts INTEGER NOT NULL DEFAULT 0,
    created_at TEXT NOT NULL
);
CREATE TABLE psp_tokens (
    token TEXT PRIMARY KEY,
    behaviour TEXT NOT NULL,
    brand TEXT NOT NULL,
    last4 TEXT NOT NULL
);
CREATE TABLE events (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    ts TEXT NOT NULL,
    user_id TEXT,
    correlation_id TEXT,
    type TEXT NOT NULL,
    payload TEXT NOT NULL,
    prev_hash TEXT NOT NULL,
    hash TEXT NOT NULL
);
CREATE TRIGGER events_no_update BEFORE UPDATE ON events
BEGIN SELECT RAISE(ABORT, 'events are append-only'); END;
CREATE TRIGGER events_no_delete BEFORE DELETE ON events
BEGIN SELECT RAISE(ABORT, 'events are append-only'); END;
PRAGMA user_version = 2;
"""


def test_v2_database_migrates_in_place_preserving_vault(tmp_path: Path):
    raw = sqlite3.connect(tmp_path / "gateway.sqlite3", isolation_level=None)
    raw.row_factory = sqlite3.Row
    raw.executescript(V2_SCHEMA)
    key = base64.urlsafe_b64encode(b"k" * 32).decode()
    vault_v2 = Vault(raw, key)
    user_id = vault_v2.create_user("demo@example.com", "strongpass123")
    token = vault_v2.issue_connector_token(user_id)
    vault_v2.add_address(
        user_id,
        "სახლი",
        {
            "first_name": "Nino",
            "last_name": "Beridze",
            "phone_number": "+995599000001",
            "street_address": "12 Rustaveli",
            "address_locality": "Tbilisi",
            "address_country": "GE",
            "postal_code": "0108",
        },
        default=True,
    )
    vault_v2.add_card(user_id, "ძირითადი", "visa", "1111", "tok_existing_ok", default=True)
    raw.execute("INSERT INTO sessions (id, user_id, expires_at) VALUES ('sess1', ?, '2099-01-01T00:00:00+00:00')", (user_id,))
    raw.execute(
        "INSERT INTO events (ts, user_id, correlation_id, type, payload, prev_hash, hash)"
        " VALUES ('2026-01-01', ?, NULL, 'test', '{}', '0', '1')",
        (user_id,),
    )
    raw.execute(
        "INSERT INTO briefs (id, user_id, description, details, budget, quantity, address_label, card_label, created_at)"
        " VALUES ('brf_1', ?, 'shoes', '{}', 10000, 1, 'სახლი', 'ძირითადი', '2026-01-01')",
        (user_id,),
    )
    raw.execute(
        "INSERT INTO offers (id, user_id, brief_id, status, dropped, created_at)"
        " VALUES ('ofr_1', ?, 'brf_1', 'pending', '[]', '2026-01-01')",
        (user_id,),
    )
    raw.close()

    migrated = connect(tmp_path)
    try:
        assert migrated.execute("PRAGMA user_version").fetchone()[0] == SCHEMA_VERSION
        tables = {r[0] for r in migrated.execute("SELECT name FROM sqlite_master WHERE type = 'table'").fetchall()}
        assert {"users", "connector_tokens", "addresses", "cards", "sessions", "seen_ids", "offers", "offer_options", "purchases"} <= tables
        assert not ({"mandates", "briefs", "payments", "psp_tokens", "events"} & tables)

        vault_v3 = Vault(migrated, key)
        assert vault_v3.authenticate("demo@example.com", "strongpass123") == user_id
        assert vault_v3.user_for_token(token) == user_id
        assert [a["label"] for a in vault_v3.addresses(user_id)] == ["სახლი"]
        assert vault_v3.card_token(user_id, "ძირითადი") == ("ძირითადი", "tok_existing_ok")
        assert migrated.execute("SELECT user_id FROM sessions WHERE id = 'sess1'").fetchone()["user_id"] == user_id

        # v3 offer/purchase columns exist and accept inserts
        migrated.execute(
            "INSERT INTO offers (id, user_id, address_label, card_label, status, dropped, created_at)"
            " VALUES ('ofr_v3', ?, 'სახლი', 'ძირითადი', 'pending', '[]', '2026-12-06')",
            (user_id,),
        )
        migrated.execute(
            "INSERT INTO purchases (id, user_id, offer_id, option_idx, checkout_id, card_label, status, order_id, order_label, order_url, created_at, updated_at)"
            " VALUES ('pur_v3', ?, 'ofr_v3', 1, 'chk_1', 'ძირითადი', 'paid', 'ord_1', '#1001', 'https://shop/orders/1', '2026-12-06', '2026-12-06')",
            (user_id,),
        )
    finally:
        migrated.close()


def test_v1_database_still_rejected(tmp_path: Path):
    raw = sqlite3.connect(tmp_path / "gateway.sqlite3", isolation_level=None)
    raw.execute("CREATE TABLE users (id TEXT PRIMARY KEY)")
    raw.execute("PRAGMA user_version = 1")
    raw.close()

    with pytest.raises(RuntimeError, match="older schema"):
        connect(tmp_path)
