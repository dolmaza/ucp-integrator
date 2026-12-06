"""A signed Flitt callback, end to end [N15(h)]: the mock agent gets a token, the shop's
charge stays `needs_review` (Flitt answers `processing`), then the faked Flitt posts a
signed callback. The layer reads the order's status and settles the payment through the
same finalize as the charge path, once: one receipt, one `payment_charged` audit entry,
one ledger move. A second callback reads nothing and changes nothing.
"""

import sys
import uuid
from collections.abc import Callable
from pathlib import Path
from typing import Any

import httpx2
import pytest
from sqlalchemy import select

from ap2_mandates import receipts
from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db import audit
from flitt_ap2_layer.db.schema import audit_log, mandate_sets, payment_requests, payments
from flitt_ap2_layer.settings import Settings as LayerSettings
from mock_client.scenarios import World, checkout, list_shops, request_payment, set_limits
from mock_client.settings import SHOP_A

sys.path.insert(0, str(Path(__file__).parent))
from e2e_support import DEMO_PASSWORD, DEV_REGISTRY, FakeFlitt, shop_auth  # noqa: E402

pytestmark = pytest.mark.anyio

LINES = [{"id": "tea-01", "title": "Georgian tea, 100 g", "price": 4000, "quantity": 2}]
STATUS_READ = "/api/status/order_id"


@pytest.fixture
def layer_settings(make_settings: Callable[..., LayerSettings]) -> LayerSettings:
    return make_settings(
        shop_registry_path=DEV_REGISTRY, demo_password=DEMO_PASSWORD, flitt_charge_mode="real"
    )


@pytest.fixture
def fake_flitt() -> FakeFlitt:
    return FakeFlitt(charge="processing")


@pytest.fixture
def flitt_transport(fake_flitt: FakeFlitt) -> httpx2.AsyncBaseTransport:
    return fake_flitt.transport


async def charged_actions(ctx: AppContext, payment_id: str) -> list[str]:
    async with ctx.engines.read.connect() as conn:
        rows = await conn.execute(
            select(audit_log.c.action).where(audit_log.c.subject == payment_id)
        )
        return [r.action for r in rows if r.action == "payment_charged"]


async def test_signed_callback_settles_a_needs_review_payment_once(
    world: tuple[World, Any],
    layer_client: httpx2.AsyncClient,
    layer_ctx: AppContext,
    fake_flitt: FakeFlitt,
) -> None:
    w, _ = world
    await list_shops(w)
    limits = await set_limits(w, amount_max=10000, budget_max=20000, shop_ids=[SHOP_A])
    purchase = await checkout(w, limits, SHOP_A, LINES)
    payment = await request_payment(w, purchase)
    body = {
        "token": payment.token,
        "checkout_hash": purchase.transaction_id,
        "amount": purchase.amount,
        "currency": purchase.currency,
        "shop_order_ref": f"order-{uuid.uuid4().hex[:8]}",
    }
    first = await layer_client.post("/shop/v1/charges", headers=shop_auth(SHOP_A), json=body)
    assert first.status_code == 202, first.text
    payment_id = first.json()["payment_id"]
    read = await layer_client.get(f"/shop/v1/payments/{payment_id}", headers=shop_auth(SHOP_A))
    assert read.json()["status"] == "needs_review"
    async with layer_ctx.engines.read.connect() as conn:
        row = (await conn.execute(select(payments).where(payments.c.id == payment_id))).one()
        ledger = (
            await conn.execute(select(mandate_sets).where(mandate_sets.c.id == row.mandate_set_id))
        ).one()
    assert (ledger.spent, ledger.reserved) == (0, purchase.amount)
    order_id = row.flitt_order_id
    reads_before = fake_flitt.paths().count(STATUS_READ)

    # Flitt now holds the order as approved and posts a signed callback.
    fake_flitt.status = "approved"
    callback = await layer_client.post("/flitt/callback", json=fake_flitt.callback(order_id))
    assert callback.status_code == 200
    assert callback.json() == {"received": True}
    assert fake_flitt.paths().count(STATUS_READ) == reads_before + 1
    assert fake_flitt.paths().count("/api/recurring") == 1

    async with layer_ctx.engines.read.connect() as conn:
        row = (await conn.execute(select(payments).where(payments.c.id == payment_id))).one()
        ledger = (
            await conn.execute(select(mandate_sets).where(mandate_sets.c.id == row.mandate_set_id))
        ).one()
        request = (
            await conn.execute(
                select(payment_requests).where(payment_requests.c.id == payment.payment_request_id)
            )
        ).one()
    assert row.state == "charged"
    assert (ledger.spent, ledger.reserved) == (purchase.amount, 0)
    assert await charged_actions(layer_ctx, payment_id) == ["payment_charged"]
    async with layer_ctx.engines.read.connect() as conn:
        assert (await audit.verify_chain(conn)).ok

    # The receipt is the charge path's: receipt key, the request's reference.
    receipt_keys = [k for k in layer_ctx.keys.jwks()["keys"] if k["ap2_role"] == "receipt"]
    claims = receipts.verify_receipt(row.receipt, receipt_keys)
    assert isinstance(claims, receipts.PaymentReceipt)
    assert claims.status == "Success"
    assert claims.payment_id == payment_id
    assert claims.reference == request.closed_digest

    # The shop's repeat gets the settled payment; a second callback reads nothing.
    repeat = await layer_client.post("/shop/v1/charges", headers=shop_auth(SHOP_A), json=body)
    assert repeat.status_code == 200
    assert repeat.json()["receipt"] == row.receipt
    again = await layer_client.post("/flitt/callback", json=fake_flitt.callback(order_id))
    assert again.status_code == 200
    assert fake_flitt.paths().count(STATUS_READ) == reads_before + 1
    assert await charged_actions(layer_ctx, payment_id) == ["payment_charged"]
