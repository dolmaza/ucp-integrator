"""`GET /.well-known/jwks.json` and `GET /healthz` (part 03, section 5; D3 rows 26, 27)."""

from typing import Any

from fastapi import APIRouter
from fastapi.responses import JSONResponse
from sqlalchemy import text

from flitt_ap2_layer.api import rfc3339
from flitt_ap2_layer.context import Ctx
from flitt_ap2_layer.keys import key_paths
from flitt_ap2_layer.log import get_logger
from flitt_ap2_layer.startup import check_registry

router = APIRouter()
_log = get_logger("flitt_ap2_layer.api.wellknown")


@router.get("/.well-known/jwks.json")
async def jwks(ctx: Ctx) -> dict[str, list[dict[str, Any]]]:
    """Both public keys, consent and receipt, as a JWK Set (RFC 7517)."""
    return ctx.keys.jwks()


async def _db_ok(ctx: Ctx) -> bool:
    try:
        async with ctx.engines.read.connect() as conn:
            await conn.execute(text("SELECT 1 FROM audit_log LIMIT 1"))
    except Exception:  # any failure means the database is not usable
        _log.warning("healthz_db_failed")
        return False
    return True


@router.get("/healthz")
async def healthz(ctx: Ctx) -> JSONResponse:
    """503 when any of `db`, `keys`, `registry`, `reconciler_ok` is false; else 200."""
    settings = ctx.settings
    health = ctx.health
    db = await _db_ok(ctx)
    keys = all(path.is_file() for path in key_paths(settings.keys_dir).values())
    registry = not check_registry(settings)
    reconciler_ok = ctx.reconciler_ok()
    last_error = (
        {"error": health.flitt_last_error, "at": rfc3339(health.flitt_last_error_at)}
        if health.flitt_last_error is not None and health.flitt_last_error_at is not None
        else None
    )
    body = {
        "db": db,
        "keys": keys,
        "registry": registry,
        "card_saved": health.card_saved,
        "flitt_card_mode": settings.flitt_card_mode,
        "flitt_charge_mode": settings.flitt_charge_mode,
        "flitt_refund_mode": settings.flitt_refund_mode,
        "callback_base_url_set": bool(settings.flitt_callback_base_url),
        "reconciler_last_run": (
            rfc3339(health.reconciler_last_run) if health.reconciler_last_run else None
        ),
        "reconciler_ok": reconciler_ok,
        "callbacks_bad_signature": health.callbacks_bad_signature,
        "flitt_last_error": last_error,
    }
    status = 200 if db and keys and registry and reconciler_ok else 503
    return JSONResponse(body, status_code=status)
