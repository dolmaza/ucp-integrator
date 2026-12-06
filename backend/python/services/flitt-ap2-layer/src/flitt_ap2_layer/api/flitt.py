"""Flitt door: POST /flitt/callback [E, K, Q6, R8e, N16c, D3 row 25].

Steps: refuse a body over 64 KiB (413, not stored, one log line); store the raw body in
`flitt_events` with the result of the signature check; answer 200; then, only for a good
signature whose `order_id` is one of our orders that is not final, read that order's
status and act on the status answer, never on the callback body. A repeat callback is
stored again but changes nothing once the order is final (the save is gated on `pending`).

T13 handles card-save orders; T21 added payment orders: an open payment (`charging` or
`needs_review`) is settled by the reconciler's own status read and the charge's finalize.
"""

import json
from collections.abc import Mapping
from typing import Any
from urllib.parse import parse_qsl

from fastapi import APIRouter, BackgroundTasks, Request
from sqlalchemy import update

from flitt_ap2_layer.api import error_codes as ec
from flitt_ap2_layer.api.errors import ApiError
from flitt_ap2_layer.context import AppContext, Ctx
from flitt_ap2_layer.db import audit
from flitt_ap2_layer.db.schema import flitt_events
from flitt_ap2_layer.flitt.signature import verify_signature
from flitt_ap2_layer.log import get_logger
from flitt_ap2_layer.services import cards as card_service
from flitt_ap2_layer.services import reconciler

router = APIRouter()

CALLBACK_LIMIT = 64 * 1024
ORDER_ID_MAX = 100  # an unsigned body's order id is cut to this before it is stored or logged
ACTION_BAD_SIGNATURE = "flitt_callback_bad_signature"

_log = get_logger("flitt_ap2_layer.api.flitt")


def parse_flitt_fields(body: bytes, content_type: str) -> dict[str, Any] | None:
    """The fields of a Flitt callback or return body: JSON (with or without the
    `{"response": {...}}` wrapper) or a form. None when the body is neither.

    The result holds the saved-card token: never log it, echo it or put it in an error."""
    if "application/x-www-form-urlencoded" in content_type:
        try:
            text = body.decode("utf-8")
        except UnicodeDecodeError:
            return None
        return dict(parse_qsl(text, keep_blank_values=True))
    try:
        data = json.loads(body)
    except ValueError:
        return None
    if isinstance(data, dict) and isinstance(data.get("response"), dict):
        data = data["response"]
    if not isinstance(data, dict):
        return None
    return {str(k): v for k, v in data.items()}


def signed_order_id(fields: Mapping[str, Any] | None, secret: str) -> str | None:
    """The `order_id` of fields that carry a valid Flitt signature, else None."""
    if not fields or not verify_signature(fields, secret):
        return None
    order_id = fields.get("order_id")
    return order_id if isinstance(order_id, str) and order_id else None


async def _settle(ctx: AppContext, event_id: int, order_id: str) -> None:
    """Status read for our non-final order, then mark the event handled. Runs after the
    200 is sent, so a failure is logged here (class name only) and the event stays
    unhandled."""
    try:
        if await card_service.settle_save_order(ctx, order_id) is None:
            await reconciler.settle_payment_order(ctx, order_id)
    except Exception as exc:
        _log.error("flitt_callback_settle_failed", event_id=event_id, error=type(exc).__name__)
        return
    async with ctx.engines.write.begin() as conn:
        await conn.execute(
            update(flitt_events).where(flitt_events.c.id == event_id).values(handled=1)
        )


@router.post("/flitt/callback", include_in_schema=False)
async def flitt_callback(request: Request, ctx: Ctx, tasks: BackgroundTasks) -> dict[str, bool]:
    body = await request.body()
    if len(body) > CALLBACK_LIMIT:
        _log.warning("flitt_callback_too_large", size=len(body))
        raise ApiError(
            413,
            ec.REQUEST_INVALID,
            rule=ec.RULE_BODY_SIZE,
            message=f"the callback body is larger than {CALLBACK_LIMIT} bytes",
        )
    fields = parse_flitt_fields(body, request.headers.get("content-type", ""))
    raw_order_id = (fields or {}).get("order_id")
    stored_order_id = raw_order_id[:ORDER_ID_MAX] if isinstance(raw_order_id, str) else None
    order_id = signed_order_id(fields, ctx.settings.flitt_secret_key.get_secret_value())
    good = order_id is not None
    now = ctx.clock()
    async with ctx.engines.write.begin() as conn:
        result = await conn.execute(
            flitt_events.insert()
            .values(
                received_at=now,
                order_id=stored_order_id,
                signature_ok=1 if good else 0,
                body=body.decode("utf-8", errors="replace"),
                handled=0,
            )
            .returning(flitt_events.c.id)
        )
        event_id = int(result.scalar_one())
        if not good:
            await audit.append(
                conn,
                at=now,
                actor=audit.ACTOR_FLITT,
                action=ACTION_BAD_SIGNATURE,
                subject=stored_order_id,
                decision="ignored",
                detail={"event_id": event_id},
            )
    if not good:
        ctx.health.count_bad_signature()
        _log.warning("flitt_callback_bad_signature", event_id=event_id, order_id=stored_order_id)
        return {"received": True}
    _log.info("flitt_callback", event_id=event_id, order_id=order_id)
    tasks.add_task(_settle, ctx, event_id, order_id)
    return {"received": True}
