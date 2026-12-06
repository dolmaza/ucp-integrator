"""Agent door: payment requests (part 03, 2.5 to 2.7; CONTRACTS.md 3.4 to 3.6).

- `POST /payment-requests`: signed, `Idempotency-Key` required; the stored answer is
  rebuilt from the `payment_requests` row [R4].
- `GET /payment-requests/{id}`: signed; 404 unless the request is this agent key's.
- `POST /payment-requests/{id}/release`: signed, `Idempotency-Key` required (the
  `idempotency` table, scope `release:<agent_kid>`); 200 with the GET body, or 409
  `token_not_releasable` when the token is `redeemed` or `expired`.
"""

import json
from typing import Any

from fastapi import APIRouter, Request
from fastapi.responses import JSONResponse

from flitt_ap2_layer.api import error_codes as ec
from flitt_ap2_layer.api.auth_agent import SignedAgent
from flitt_ap2_layer.api.errors import ApiError, request_id_of
from flitt_ap2_layer.context import Ctx
from flitt_ap2_layer.db import audit, idempotency
from flitt_ap2_layer.services import payment_requests as service

router = APIRouter()

IDEMPOTENCY_HEADER = "idempotency-key"

_STR = {"type": "string"}
_PAYMENT_BODY_DOC: dict[str, Any] = {
    "requestBody": {
        "required": True,
        "content": {
            "application/json": {
                "schema": {
                    "type": "object",
                    "required": ["payment_mandate", "checkout_jwt"],
                    "properties": {"payment_mandate": _STR, "checkout_jwt": _STR},
                }
            }
        },
    }
}
_RELEASE_BODY_DOC: dict[str, Any] = {
    "requestBody": {
        "required": True,
        "content": {
            "application/json": {
                "schema": {
                    "type": "object",
                    "required": ["reason"],
                    "properties": {
                        "reason": {"type": "string", "enum": list(service.RELEASE_REASONS)}
                    },
                }
            }
        },
    }
}


def _idempotency_key(request: Request) -> str:
    return request.headers.get(IDEMPOTENCY_HEADER, "").strip()


@router.post("/payment-requests", status_code=201, openapi_extra=_PAYMENT_BODY_DOC)
async def create_payment_request(request: Request, ctx: Ctx, agent: SignedAgent) -> JSONResponse:
    key = _idempotency_key(request)
    if not key:
        async with ctx.engines.write.begin() as conn:
            await audit.append(
                conn,
                at=ctx.clock(),
                actor=audit.agent_actor(agent.keyid),
                action=service.ACTION_REQUEST,
                decision=ec.IDEMPOTENCY_KEY_MISSING,
            )
        raise ApiError(422, ec.IDEMPOTENCY_KEY_MISSING, message="send an Idempotency-Key header")
    answer = await service.request_payment(
        ctx,
        agent_kid=agent.keyid,
        idem_key=key,
        request_hash=idempotency.request_hash(request.url.path, agent.body),
        body=agent.body,
    )
    return JSONResponse(answer.body, status_code=answer.status_code, headers=answer.headers)


@router.get("/payment-requests/{payment_request_id}")
async def read_payment_request(
    payment_request_id: str, request: Request, ctx: Ctx, agent: SignedAgent
) -> dict[str, Any]:
    return await service.read_payment_request(
        ctx, payment_request_id, agent_kid=agent.keyid, request_id=request_id_of(request)
    )


def _release_reason(body: bytes) -> str:
    try:
        data = json.loads(body)
    except ValueError:
        raise ApiError(422, ec.REQUEST_INVALID, rule="body", message="body is not JSON") from None
    reason = data.get("reason") if isinstance(data, dict) else None
    if reason not in service.RELEASE_REASONS:
        raise ApiError(
            422,
            ec.REQUEST_INVALID,
            rule="reason",
            message="reason must be one of " + ", ".join(service.RELEASE_REASONS),
        )
    return str(reason)


@router.post("/payment-requests/{payment_request_id}/release", openapi_extra=_RELEASE_BODY_DOC)
async def release_payment_request(
    payment_request_id: str, request: Request, ctx: Ctx, agent: SignedAgent
) -> JSONResponse:
    key = _idempotency_key(request)
    if not key:
        raise ApiError(422, ec.IDEMPOTENCY_KEY_MISSING, message="send an Idempotency-Key header")
    reason = _release_reason(agent.body)
    scope = idempotency.scope_for("release", agent.keyid)
    digest = idempotency.request_hash(request.url.path, agent.body)
    now = ctx.clock()
    async with ctx.engines.write.begin() as conn:
        stored = await idempotency.lookup(conn, scope, key, digest)
        if stored is None:
            result = await service.release_in(
                conn,
                now=now,
                reason=reason,
                payment_request_id=payment_request_id,
                agent_kid=agent.keyid,
            )
            if result is None:
                raise ApiError(404, ec.NOT_FOUND, message="no such payment request")
            if result.token_state in (service.EXPIRED, "redeemed"):
                raise ApiError(
                    409,
                    ec.TOKEN_NOT_RELEASABLE,
                    message=f"the token is {result.token_state}",
                    token_state=result.token_state,
                )
            body = await service.release_view(
                ctx, conn, result.payment_request_id, request_id=request_id_of(request)
            )
            await idempotency.store(conn, scope, key, digest, 200, body, now=now)
            stored = idempotency.StoredAnswer(200, body)
    return JSONResponse(stored.body, status_code=stored.status_code)
