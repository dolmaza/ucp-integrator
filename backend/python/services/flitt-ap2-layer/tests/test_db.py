"""Storage: C4, the schema, the gated races, the audit chain, idempotency, hidden parameters."""

import asyncio
import json
import sqlite3
from collections.abc import AsyncIterator
from pathlib import Path

import pytest
from sqlalchemy import text, update
from sqlalchemy.exc import IntegrityError
from sqlalchemy.ext.asyncio import AsyncConnection

from flitt_ap2_layer.api.errors import ApiError
from flitt_ap2_layer.db import audit, idempotency
from flitt_ap2_layer.db.engine import (
    Engines,
    SchemaVersionError,
    init_schema,
    make_engines,
)
from flitt_ap2_layer.db.schema import SCHEMA_VERSION, audit_log, metadata

pytestmark = pytest.mark.anyio

NOW = 1_796_552_100


@pytest.fixture
async def engines(tmp_path: Path) -> AsyncIterator[Engines]:
    e = make_engines(f"sqlite+aiosqlite:///{tmp_path / 'ap2-layer.db'}")
    await init_schema(e)
    yield e
    await e.dispose()


async def _seed_mandate_set(conn: AsyncConnection, budget_max: int | None) -> None:
    await conn.execute(
        text(
            "INSERT INTO proposals (id, agent_kid, agent_jwk, kind, limits, state, created_at,"
            " expires_at) VALUES ('lp_1','kid','{}','general','{}','confirmed',:n,:n)"
        ),
        {"n": NOW},
    )
    await conn.execute(
        text(
            "INSERT INTO mandate_sets (id, proposal_id, kind, agent_kid, agent_jwk,"
            " open_checkout, open_checkout_digest, open_payment, open_payment_jwt_digest,"
            " currency, budget_max, state, exp, created_at) VALUES ('ms_1','lp_1','general',"
            "'kid','{}','oc','ocd','op','opd','GEL',:b,'active',:n,:n)"
        ),
        {"b": budget_max, "n": NOW},
    )


RESERVE = text(
    "UPDATE mandate_sets SET reserved=reserved+:a WHERE id='ms_1' AND state='active'"
    " AND (budget_max IS NULL OR spent+reserved+:a<=budget_max) RETURNING id"
)


async def _reserve(e: Engines, amount: int) -> bool:
    async with e.write.begin() as conn:
        return (await conn.execute(RESERVE, {"a": amount})).first() is not None


async def test_schema_version_and_every_table(engines: Engines) -> None:
    async with engines.read.connect() as conn:
        assert (await conn.execute(text("PRAGMA user_version"))).scalar_one() == SCHEMA_VERSION
        assert (await conn.execute(text("PRAGMA journal_mode"))).scalar_one() == "wal"
        assert (await conn.execute(text("PRAGMA foreign_keys"))).scalar_one() == 1
        names = {
            row[0]
            for row in await conn.execute(text("SELECT name FROM sqlite_master"))
            if not row[0].startswith("sqlite_")
        }
    expected = set(metadata.tables) | {
        index.name for table in metadata.tables.values() for index in table.indexes
    }
    assert expected <= names
    assert {"uq_payment_requests_agent_idem", "uq_payment_requests_live_txn"} <= names


async def test_other_schema_number_is_refused(tmp_path: Path) -> None:
    path = tmp_path / "old.db"
    with sqlite3.connect(path) as raw:
        raw.execute("CREATE TABLE t (x)")
        raw.execute("PRAGMA user_version=7")
    e = make_engines(f"sqlite+aiosqlite:///{path}")
    with pytest.raises(SchemaVersionError):
        await init_schema(e)
    await e.dispose()


async def test_c4_begin_immediate_takes_the_write_lock_at_begin(
    engines: Engines, tmp_path: Path
) -> None:
    async with engines.write.begin() as conn:
        await conn.execute(text("SELECT 1"))  # no write yet
        other = sqlite3.connect(tmp_path / "ap2-layer.db", timeout=0)
        with pytest.raises(sqlite3.OperationalError, match="locked"):
            other.execute("BEGIN IMMEDIATE")
        other.close()


async def test_c4_ten_reservations_of_30_against_100_give_three_winners(
    engines: Engines,
) -> None:
    async with engines.write.begin() as conn:
        await _seed_mandate_set(conn, 100)
    results = await asyncio.gather(*(_reserve(engines, 30) for _ in range(10)))
    assert results.count(True) == 3
    async with engines.read.connect() as conn:
        reserved = (await conn.execute(text("SELECT reserved FROM mandate_sets"))).scalar_one()
    assert reserved == 90


async def test_last_of_a_budget_one_wins_one_waits(engines: Engines) -> None:
    async with engines.write.begin() as conn:
        await _seed_mandate_set(conn, 100)
    results = await asyncio.gather(_reserve(engines, 60), _reserve(engines, 60))
    assert sorted(results) == [False, True]  # the loser becomes pending_approval


async def test_two_concurrent_redeems_of_one_token_one_wins(engines: Engines) -> None:
    async with engines.write.begin() as conn:
        await _seed_mandate_set(conn, None)
        await conn.execute(
            text(
                "INSERT INTO cards (id, flitt_order_id, state, simulated, created_at)"
                " VALUES ('card_1','sim-card_1','saved',1,:n)"
            ),
            {"n": NOW},
        )
        await conn.execute(
            text(
                "INSERT INTO payment_requests (id, mandate_set_id, agent_kid, state, live,"
                " idem_key, request_hash, created_at, transaction_id)"
                " VALUES ('pr_1','ms_1','kid','allowed',1,'k','h',:n,'txn')"
            ),
            {"n": NOW},
        )
        await conn.execute(
            text(
                "INSERT INTO payment_tokens (id, token_clear, payment_request_id, shop_id,"
                " transaction_id, amount, currency, card_id, state, issued_at, expires_at)"
                " VALUES ('t1','ap2t_x','pr_1','shop','txn',80,'GEL','card_1','issued',:n,:e)"
            ),
            {"n": NOW, "e": NOW + 600},
        )
    redeem = text(
        "UPDATE payment_tokens SET state='redeemed', ended_at=:now, token_clear=NULL"
        " WHERE id='t1' AND state='issued' AND expires_at>:now AND shop_id='shop'"
        " AND transaction_id='txn' AND amount=80 AND currency='GEL' RETURNING payment_request_id"
    )

    async def one() -> bool:
        async with engines.write.begin() as conn:
            return (await conn.execute(redeem, {"now": NOW + 1})).first() is not None

    assert sorted(await asyncio.gather(one(), one())) == [False, True]


async def test_audit_chain_appends_and_verifies(engines: Engines) -> None:
    async with engines.write.begin() as conn:
        first = await audit.append(conn, at=NOW, actor="system", action="start")
        second = await audit.append(
            conn,
            at=NOW + 1,
            actor=audit.agent_actor("kid"),
            action="payment_request",
            subject="pr_1",
            decision="allowed",
            detail={"amount": 8000, "token": "ap2t_abc"[:8], "note": "ქართული"},
        )
    assert (first, second) == (1, 2)
    async with engines.read.connect() as conn:
        rows = (await conn.execute(audit_log.select().order_by(audit_log.c.seq))).all()
        check = await audit.verify_chain(conn)
    assert rows[0].prev_hash == "0" * 64
    assert rows[1].prev_hash == rows[0].hash
    assert check.ok and check.count == 2 and check.broken_at is None


async def test_a_changed_row_breaks_the_chain(engines: Engines) -> None:
    async with engines.write.begin() as conn:
        for n in range(3):
            await audit.append(conn, at=NOW + n, actor="user", action="a", decision="yes")
    async with engines.write.begin() as conn:
        await conn.execute(update(audit_log).where(audit_log.c.seq == 2).values(decision="no"))
    async with engines.read.connect() as conn:
        check = await audit.verify_chain(conn)
    assert not check.ok and check.broken_at == 2


async def test_audit_append_needs_a_transaction(engines: Engines) -> None:
    async with engines.read.connect() as conn:
        await conn.commit()
        with pytest.raises(RuntimeError):
            await audit.append(conn, at=NOW, actor="system", action="x")


async def test_idempotency_store_replay_and_reuse(engines: Engines) -> None:
    scope = idempotency.scope_for("proposals", "kid")
    digest = idempotency.request_hash("/agent/v1/limits/proposals", b'{"a":1}')
    async with engines.write.begin() as conn:
        assert await idempotency.lookup(conn, scope, "key-1", digest) is None
        await idempotency.store(conn, scope, "key-1", digest, 201, {"id": "lp_1"}, now=NOW)
    async with engines.write.begin() as conn:
        stored = await idempotency.lookup(conn, scope, "key-1", digest)
    assert stored == idempotency.StoredAnswer(201, {"id": "lp_1"})
    other = idempotency.request_hash("/agent/v1/limits/proposals", b'{"a":2}')
    async with engines.write.begin() as conn:
        with pytest.raises(ApiError) as caught:
            await idempotency.lookup(conn, scope, "key-1", other)
    assert caught.value.status == 422 and caught.value.code == "idempotency_key_reused"
    async with engines.write.begin() as conn:  # another scope does not see the key
        assert await idempotency.lookup(conn, "release:kid", "key-1", digest) is None


async def test_idempotency_never_stores_a_5xx(engines: Engines) -> None:
    async with engines.write.begin() as conn:
        with pytest.raises(ValueError):
            await idempotency.store(conn, "s", "k", "h", 503, {}, now=NOW)


async def test_sql_error_does_not_show_bound_parameters(engines: Engines) -> None:
    secret = "ap2t_secret-token-value-123"
    async with engines.write.begin() as conn:
        await _seed_mandate_set(conn, None)
    with pytest.raises(IntegrityError) as caught:
        async with engines.write.begin() as conn:
            await conn.execute(
                text(
                    "INSERT INTO idempotency (scope, key, request_hash, status_code, response,"
                    " created_at) VALUES (:s, :k, 'h', 200, '{}', 1), (:s, :k, 'h', 200, '{}', 1)"
                ),
                {"s": secret, "k": secret},
            )
    assert secret not in str(caught.value)
    assert secret not in repr(caught.value)
    assert json.dumps(secret) not in str(caught.value)
