"""Shop door: `POST /shop/v1/payments/{payment_id}/refunds` (T23).

Needs `Idempotency-Key`: the same key and body replay the answer rebuilt from the refund
row; the same key with another body is 422 `idempotency_key_reused`. 200 means the refund
is `done`; 202 (`pending` or `unknown`, `Retry-After: 2`) means read
`GET /shop/v1/payments/{payment_id}` until the refund is `done` or `failed`.
"""

import asyncio

from fastapi import APIRouter, Request
from fastapi.responses import JSONResponse
from pydantic import BaseModel, ConfigDict, Field

from flitt_ap2_layer.api import error_codes as ec
from flitt_ap2_layer.api.auth_shop import ShopAuth
from flitt_ap2_layer.api.errors import ApiError
from flitt_ap2_layer.context import Ctx
from flitt_ap2_layer.db import idempotency
from flitt_ap2_layer.services import refunds

router = APIRouter()

IDEMPOTENCY_HEADER = "idempotency-key"
MAX_AMOUNT = 10**12


class RefundBody(BaseModel):
    model_config = ConfigDict(extra="ignore")

    amount: int = Field(strict=True, ge=1, le=MAX_AMOUNT)
    currency: str = Field(min_length=1, max_length=8)
    reason: str | None = Field(default=None, max_length=200)


class RefundAnswer(BaseModel):
    refund_id: str
    status: str
    record: str | None = None
    simulated: bool


@router.post(
    "/payments/{payment_id}/refunds",
    response_model=RefundAnswer,
    response_model_exclude_none=True,
    responses={202: {"model": RefundAnswer, "description": "pending or unknown"}},
)
async def post_refund(
    payment_id: str, body: RefundBody, request: Request, shop: ShopAuth, ctx: Ctx
) -> JSONResponse:
    deadline = asyncio.get_running_loop().time() + ctx.settings.charge_deadline_seconds
    key = request.headers.get(IDEMPOTENCY_HEADER, "").strip()
    if not key:
        raise ApiError(422, ec.IDEMPOTENCY_KEY_MISSING, message="send an Idempotency-Key header")
    refund_request = refunds.RefundRequest(
        payment_id=payment_id,
        amount=body.amount,
        currency=body.currency,
        reason=body.reason,
        idem_key=key,
        request_hash=idempotency.request_hash(request.url.path, await request.body()),
    )
    answer = await refunds.refund(ctx, shop, refund_request, deadline=deadline)
    return JSONResponse(answer.body, status_code=answer.status, headers=answer.headers)
