"""Shop door: `POST /shop/v1/tokens/void` (T21) [R8a, D3 rows 23 and 24].

The shop gives back a token it will not charge. The same service function as the agent's
release, matched on the token and the caller's `shop_id`. No `Idempotency-Key`: a repeat
finds the token already `released` and answers the same 200.
"""

from fastapi import APIRouter
from pydantic import BaseModel, ConfigDict, Field

from flitt_ap2_layer.api import error_codes as ec
from flitt_ap2_layer.api.auth_shop import ShopAuth
from flitt_ap2_layer.api.errors import ApiError
from flitt_ap2_layer.context import Ctx
from flitt_ap2_layer.services import payment_requests

router = APIRouter()

VOID_REASON = "voided_by_shop"  # `payment_tokens.end_reason` of a shop's void


class VoidBody(BaseModel):
    model_config = ConfigDict(extra="ignore")

    token: str = Field(min_length=1, max_length=200)


class VoidAnswer(BaseModel):
    token_state: str


@router.post("/tokens/void", response_model=VoidAnswer)
async def void_token(body: VoidBody, shop: ShopAuth, ctx: Ctx) -> VoidAnswer:
    result = await payment_requests.release(
        ctx,
        reason=VOID_REASON,
        token_id=payment_requests.token_id_of(body.token),
        shop_id=shop.id,
    )
    if result is None:  # unknown, or another shop's token (D3 row 24)
        raise ApiError(404, ec.NOT_FOUND, message="no such payment token")
    if result.token_state != payment_requests.RELEASED:
        raise ApiError(
            409,
            ec.TOKEN_NOT_RELEASABLE,
            message=f"the token is {result.token_state} and cannot be released",
            token_state=result.token_state,
        )
    return VoidAnswer(token_state=payment_requests.RELEASED)
