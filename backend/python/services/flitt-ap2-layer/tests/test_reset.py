"""`python -m flitt_ap2_layer.reset` (T28; part 02, section 11; D2 rows 44 and 45)."""

import asyncio
import sqlite3
from collections.abc import Callable
from pathlib import Path

import httpx2
import pytest
from sqlalchemy import insert

from flitt_ap2_layer import reset
from flitt_ap2_layer.db import audit
from flitt_ap2_layer.db.engine import init_schema, make_engines
from flitt_ap2_layer.db.schema import (
    SCHEMA_VERSION,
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

AT = 1_796_552_100
RECTOKEN = "rt-saved-card-token-0123456789abcdef"
CLEARED_TABLES = (
    "proposals",
    "mandate_sets",
    "payment_requests",
    "payment_tokens",
    "payments",
    "refunds",
    "idempotency",
    "flags",
    "flitt_events",
)


def stopped() -> bool:
    return False


def running() -> bool:
    return True


async def _seed(path: Path) -> None:
    engines = make_engines(f"sqlite+aiosqlite:///{path}")
    try:
        await init_schema(engines)
        async with engines.write.begin() as conn:
            card = {"state": "saved", "simulated": 1, "created_at": AT}
            await conn.execute(
                insert(cards).values(
                    id="card-saved",
                    flitt_order_id="sim-card-saved",
                    rectoken=RECTOKEN,
                    masked_card="444455XXXXXX1111",
                    saved_at=AT,
                    **card,
                )
            )
            await conn.execute(
                insert(cards).values(
                    id="card-pending", flitt_order_id="o-pending", **{**card, "state": "pending"}
                )
            )
            await conn.execute(
                insert(cards).values(
                    id="card-failed", flitt_order_id="o-failed", **{**card, "state": "failed"}
                )
            )
            await conn.execute(
                insert(proposals).values(
                    id="p1",
                    agent_kid="kid1",
                    agent_jwk="{}",
                    kind="general",
                    limits="{}",
                    state="confirmed",
                    created_at=AT,
                    expires_at=AT + 1800,
                )
            )
            await conn.execute(
                insert(mandate_sets).values(
                    id="m1",
                    proposal_id="p1",
                    kind="general",
                    agent_kid="kid1",
                    agent_jwk="{}",
                    open_checkout="oc",
                    open_checkout_digest="ocd",
                    open_payment="op",
                    open_payment_jwt_digest="opd",
                    currency="GEL",
                    state="active",
                    exp=AT + 86400,
                    created_at=AT,
                )
            )
            await conn.execute(
                proposals.update().where(proposals.c.id == "p1").values(mandate_set_id="m1")
            )
            await conn.execute(
                insert(payment_requests).values(
                    id="r1",
                    mandate_set_id="m1",
                    agent_kid="kid1",
                    state="allowed",
                    live=0,
                    idem_key="i1",
                    request_hash="h",
                    created_at=AT,
                )
            )
            await conn.execute(
                insert(payment_tokens).values(
                    id="t1",
                    payment_request_id="r1",
                    shop_id="s1",
                    transaction_id="tx1",
                    amount=500,
                    currency="GEL",
                    card_id="card-saved",
                    state="redeemed",
                    issued_at=AT,
                    expires_at=AT + 600,
                )
            )
            await conn.execute(
                insert(payments).values(
                    id="pay1",
                    token_id="t1",
                    payment_request_id="r1",
                    mandate_set_id="m1",
                    shop_id="s1",
                    shop_order_ref="ref1",
                    card_id="card-saved",
                    flitt_order_id="fo1",
                    amount=500,
                    currency="GEL",
                    state="charged",
                    created_at=AT,
                    updated_at=AT,
                )
            )
            await conn.execute(
                insert(refunds).values(
                    id="rf1",
                    payment_id="pay1",
                    amount=100,
                    state="done",
                    shop_id="s1",
                    idem_key="ri1",
                    request_hash="h",
                    created_at=AT,
                )
            )
            await conn.execute(
                insert(idempotency).values(
                    scope="proposals:kid1",
                    key="k1",
                    request_hash="h",
                    status_code=201,
                    response="{}",
                    created_at=AT,
                )
            )
            await conn.execute(insert(flags).values(name="decline_next", value="1"))
            await conn.execute(
                insert(flitt_events).values(received_at=AT, signature_ok=1, body="{}")
            )
            for action in ("card_saved", "proposal_confirmed", "payment_charged"):
                await audit.append(conn, at=AT, actor="user", action=action, subject="x")
    finally:
        await engines.dispose()


async def _chain(path: Path) -> audit.ChainCheck:
    engines = make_engines(f"sqlite+aiosqlite:///{path}")
    try:
        async with engines.read.connect() as conn:
            return await audit.verify_chain(conn)
    finally:
        await engines.dispose()


def chain(path: Path) -> audit.ChainCheck:
    return asyncio.run(_chain(path))


def count(path: Path, table: str, where: str = "") -> int:
    conn = sqlite3.connect(path)
    try:
        return int(conn.execute(f"SELECT count(*) FROM {table} {where}").fetchone()[0])  # noqa: S608 - test constants
    finally:
        conn.close()


def actions(path: Path) -> list[str]:
    conn = sqlite3.connect(path)
    try:
        return [row[0] for row in conn.execute("SELECT action FROM audit_log ORDER BY seq")]
    finally:
        conn.close()


def backups(path: Path) -> list[Path]:
    return sorted(path.parent.glob(f"{path.name}.bak-*"))


@pytest.fixture
def settings(make_settings: Callable[..., Settings]) -> Settings:
    return make_settings()


@pytest.fixture
def db(settings: Settings) -> Path:
    path = settings.data_dir / "ap2-layer.db"
    asyncio.run(_seed(path))
    return path


def test_refuses_without_yes(
    db: Path, settings: Settings, capsys: pytest.CaptureFixture[str]
) -> None:
    before = db.read_bytes()
    for argv in ([], ["--schema"]):
        assert reset.main(argv, settings=settings, probe=stopped) == 2
        err = capsys.readouterr().err
        assert "refused" in err and "--yes`" in err
    assert db.read_bytes() == before
    assert backups(db) == []
    assert count(db, "proposals") == 1


def test_unknown_argument_is_usage_error(
    db: Path, settings: Settings, capsys: pytest.CaptureFixture[str]
) -> None:
    assert reset.main(["--yes", "--force"], settings=settings, probe=stopped) == 2
    assert "reset --yes" in capsys.readouterr().err
    assert count(db, "proposals") == 1


def test_refuses_while_service_answers(
    db: Path, settings: Settings, capsys: pytest.CaptureFixture[str]
) -> None:
    assert reset.main(["--yes"], settings=settings, probe=running) == 2
    err = capsys.readouterr().err
    assert "docker compose stop ap2-layer" in err
    assert backups(db) == []
    assert count(db, "proposals") == 1


def test_probe_counts_any_answer_as_running() -> None:
    answering = httpx2.MockTransport(lambda _request: httpx2.Response(503))
    assert reset.service_answers(transport=answering) is True

    def unreachable(request: httpx2.Request) -> httpx2.Response:
        raise httpx2.ConnectError("name not found", request=request)

    assert reset.service_answers(transport=httpx2.MockTransport(unreachable)) is False


def test_demo_reset(db: Path, settings: Settings, capsys: pytest.CaptureFixture[str]) -> None:
    keys = settings.keys_dir
    keys.mkdir(parents=True)
    (keys / "consent.jwk.json").write_text("kept", encoding="utf-8")

    assert reset.main(["--yes"], settings=settings, probe=stopped) == 0

    for table in CLEARED_TABLES:
        assert count(db, table) == 0, table
    assert count(db, "cards") == 1
    assert count(db, "cards", f"WHERE state='saved' AND rectoken='{RECTOKEN}'") == 1
    assert actions(db) == ["card_saved", "proposal_confirmed", "payment_charged", "demo_reset"]
    check = chain(db)
    assert check.ok and check.count == 4
    assert (keys / "consent.jwk.json").read_text(encoding="utf-8") == "kept"

    [copy] = backups(db)
    assert count(copy, "proposals") == 1
    assert count(copy, "cards") == 3
    assert count(copy, "audit_log") == 3

    out = capsys.readouterr()
    assert "backup:" in out.out and "demo_reset" in out.out
    assert "kept: keys/, the saved card, 3 audit rows" in out.out
    assert RECTOKEN not in out.out + out.err


def test_backup_is_complete_under_wal(
    db: Path, settings: Settings, capsys: pytest.CaptureFixture[str]
) -> None:
    holder = sqlite3.connect(db, isolation_level=None)
    try:
        holder.execute("PRAGMA journal_mode=WAL")
        holder.execute("PRAGMA wal_autocheckpoint=0")
        holder.execute("PRAGMA wal_checkpoint(TRUNCATE)")
        for n in range(20):
            holder.execute("INSERT INTO flags(name, value) VALUES (?, ?)", (f"wal-{n}", "x" * 200))
        wal = db.with_name(db.name + "-wal")
        assert wal.stat().st_size > 0
        # The main file alone does not hold the new rows yet.
        lone = db.parent / "lone.db"
        lone.write_bytes(db.read_bytes())
        assert count(lone, "flags") == 1

        assert reset.main(["--yes"], settings=settings, probe=stopped) == 0
    finally:
        holder.close()
    [copy] = backups(db)
    assert count(copy, "flags") == 21
    assert count(db, "flags") == 0
    capsys.readouterr()


def test_schema_reset(db: Path, settings: Settings, capsys: pytest.CaptureFixture[str]) -> None:
    keys = settings.keys_dir
    keys.mkdir(parents=True)
    (keys / "receipt.jwk.json").write_text("kept", encoding="utf-8")
    conn = sqlite3.connect(db)
    conn.execute("PRAGMA user_version=0")
    conn.commit()
    conn.close()

    assert reset.main(["--schema", "--yes"], settings=settings, probe=stopped) == 0

    conn = sqlite3.connect(db)
    try:
        assert conn.execute("PRAGMA user_version").fetchone()[0] == SCHEMA_VERSION
        saved = conn.execute("SELECT id, state, rectoken FROM cards").fetchall()
    finally:
        conn.close()
    assert saved == [("card-saved", "saved", RECTOKEN)]
    for table in CLEARED_TABLES:
        assert count(db, table) == 0, table
    assert actions(db) == [
        "card_saved",
        "proposal_confirmed",
        "payment_charged",
        "schema_reset",
    ]
    check = chain(db)
    assert check.ok and check.count == 4
    assert (keys / "receipt.jwk.json").read_text(encoding="utf-8") == "kept"
    assert not db.with_name(db.name + ".new").exists()

    [copy] = backups(db)
    assert count(copy, "proposals") == 1

    out = capsys.readouterr()
    assert "schema_reset" in out.out
    assert RECTOKEN not in out.out + out.err


def test_demo_reset_refuses_other_schema_number(
    db: Path, settings: Settings, capsys: pytest.CaptureFixture[str]
) -> None:
    conn = sqlite3.connect(db)
    conn.execute("PRAGMA user_version=0")
    conn.commit()
    conn.close()
    assert reset.main(["--yes"], settings=settings, probe=stopped) == 2
    assert "--schema --yes" in capsys.readouterr().err
    assert backups(db) == []
    assert count(db, "proposals") == 1


def test_missing_database_is_one_line(
    settings: Settings, capsys: pytest.CaptureFixture[str]
) -> None:
    assert reset.main(["--yes"], settings=settings, probe=stopped) == 2
    out = capsys.readouterr()
    assert out.out == ""
    assert out.err.count("\n") == 1
    assert "no database file" in out.err and "DATA_DIR" in out.err
