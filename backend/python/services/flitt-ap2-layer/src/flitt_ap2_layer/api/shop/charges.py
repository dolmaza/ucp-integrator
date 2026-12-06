"""Shop door: `POST /shop/v1/charges` and `GET /shop/v1/payments/{payment_id}` (T16).

On the shop door only 200 means paid. The charge deadline (`CHARGE_DEADLINE_SECONDS`)
counts from the moment the handler is entered; at the deadline the answer is 202
`needs_review` while the shielded charge task runs on to its finalize.
"""

import asyncio
from typing import Any

from fastapi import APIRouter
from fastapi.responses import JSONResponse
from pydantic import BaseModel, ConfigDict, Field

from flitt_ap2_layer.api.auth_shop import ShopAuth
from flitt_ap2_layer.context import Ctx
from flitt_ap2_layer.services import charges, refunds

router = APIRouter()


class ChargeBody(BaseModel):
    model_config = ConfigDict(extra="ignore")

    token: str = Field(min_length=1, max_length=200)
    checkout_hash: str = Field(min_length=1, max_length=200)
    amount: int = Field(strict=True)
    currency: str = Field(min_length=1, max_length=8)
    shop_order_ref: str = Field(min_length=1, max_length=200)


class ChargeAnswer(BaseModel):
    payment_id: str
    status: str
    receipt: str | None = None
    simulated: bool | None = None
    status_url: str | None = None


class PaymentAnswer(BaseModel):
    payment_id: str
    status: str
    receipt: str | None = None
    decline_reason: str | None = None
    simulated: bool
    refunded: int
    refunds: list[dict[str, Any]]


@router.post(
    "/charges",
    response_model=ChargeAnswer,
    response_model_exclude_none=True,
    responses={202: {"model": ChargeAnswer, "description": "needs_review"}},
)
async def post_charge(body: ChargeBody, shop: ShopAuth, ctx: Ctx) -> JSONResponse:
    deadline = asyncio.get_running_loop().time() + ctx.settings.charge_deadline_seconds
    request = charges.ChargeRequest(
        token=body.token,
        checkout_hash=body.checkout_hash,
        amount=body.amount,
        currency=body.currency,
        shop_order_ref=body.shop_order_ref,
    )
    answer = await charges.charge(ctx, shop, request, deadline=deadline)
    return JSONResponse(answer.body, status_code=answer.status, headers=answer.headers)


@router.get(
    "/payments/{payment_id}", response_model=PaymentAnswer, response_model_exclude_none=True
)
async def get_payment(payment_id: str, shop: ShopAuth, ctx: Ctx) -> dict[str, Any]:
    body = await charges.payment_view(ctx, shop, payment_id)
    body["refunds"] = await refunds.refund_list(ctx, payment_id)
    return body
