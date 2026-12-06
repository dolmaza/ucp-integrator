"""Agent door: GET /agent/v1/shops, the registry's shops; unsigned (part 03, 2.2)."""

from fastapi import APIRouter
from pydantic import BaseModel

from flitt_ap2_layer.context import Ctx
from flitt_ap2_layer.registry import shop_registry

router = APIRouter()


class ShopOut(BaseModel):
    id: str
    name: str
    website: str
    gateway_url: str


class ShopsOut(BaseModel):
    shops: list[ShopOut]


@router.get("/shops", response_model=ShopsOut)
async def list_shops(ctx: Ctx) -> ShopsOut:
    return ShopsOut(
        shops=[
            ShopOut(id=s.id, name=s.name, website=s.website, gateway_url=s.gateway_url)
            for s in shop_registry(ctx).shops
        ]
    )
