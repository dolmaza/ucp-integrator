"""The reconciler uses the approval service's expiry and settles open refunds."""

import sqlite3
from typing import Any

import anyio.to_thread
import pytest

from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.services import approvals, reconciler
from flitt_ap2_layer.services import refunds as refund_service

pytestmark = pytest.mark.anyio


async def test_approval_expiry_is_the_approval_services(
    ctx: AppContext, monkeypatch: pytest.MonkeyPatch
) -> None:
    seen: list[int] = []

    async def fake(conn: Any, now: int) -> int:
        seen.append(now)
        return 7

    monkeypatch.setattr(approvals, "expire_approvals", fake)
    async with ctx.engines.write.begin() as conn:
        assert await reconciler._expire_approvals(conn, 123) == 7
    assert 123 in seen  # the start-up tick may have called it too


async def test_tick_settles_only_old_refunds_that_are_not_final(
    ctx: AppContext, monkeypatch: pytest.MonkeyPatch
) -> None:
    assert reconciler.settle_open_refunds in reconciler.REFUND_SETTLERS
    settled: list[str] = []

    async def fake(ctx: AppContext, refund_id: str) -> None:
        settled.append(refund_id)

    monkeypatch.setattr(refund_service, "settle_refund", fake)

    young = ctx.clock() - reconciler.REFUND_QUIET_SECONDS + 1

    def insert_rows() -> None:
        # Plain sqlite3 leaves foreign keys off, so the rows need no payments behind them.
        database = sqlite3.connect(ctx.settings.data_dir / "ap2-layer.db", timeout=10)
        rows = [("pending", 1), ("unknown", 1), ("done", 1), ("failed", 1), ("young", young)]
        for n, (name, created_at) in enumerate(rows):
            state = "pending" if name == "young" else name
            database.execute(
                "INSERT INTO refunds (id, payment_id, amount, state, simulated, shop_id,"
                " idem_key, request_hash, created_at) VALUES (?, ?, 100, ?, 0, 'shop', ?, 'h', ?)",
                (f"rf_{name}", f"pay_{n}", state, f"k{n}", created_at),
            )
        database.commit()
        database.close()

    # In a thread: a blocking call here would stop the loop that the app's own writers need.
    await anyio.to_thread.run_sync(insert_rows)
    await reconciler.settle_open_refunds(ctx)
    assert sorted(settled) == ["rf_pending", "rf_unknown"]
