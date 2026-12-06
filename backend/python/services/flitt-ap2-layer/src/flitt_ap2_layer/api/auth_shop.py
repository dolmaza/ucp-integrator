"""Shop-door authentication: `Authorization: Bearer <shop key>` to a registry shop.

The registry stores only the SHA-256 hex of each shop key; `Registry.by_shop_key` compares
the presented key's hash with every entry through `hmac.compare_digest`, with no early exit
(part 03, section 3). A missing, malformed or unknown key answers 401 `shop_key_invalid`.
The key itself never reaches a log line or an error body.
"""

from typing import Annotated

from fastapi import Depends, Request

from flitt_ap2_layer.api import error_codes as ec
from flitt_ap2_layer.api.errors import ApiError
from flitt_ap2_layer.context import get_context
from flitt_ap2_layer.registry import Shop, shop_registry

_SCHEME = "bearer"


def shop_of(request: Request) -> Shop:
    """The registry shop whose key the request carries; 401 `shop_key_invalid` otherwise."""
    header = request.headers.get("authorization", "")
    scheme, _, raw_key = header.partition(" ")
    raw_key = raw_key.strip()
    if scheme.lower() != _SCHEME or not raw_key:
        raise ApiError(401, ec.SHOP_KEY_INVALID, message="missing or malformed Bearer shop key")
    shop = shop_registry(get_context(request)).by_shop_key(raw_key)
    if shop is None:
        raise ApiError(401, ec.SHOP_KEY_INVALID, message="the shop key is not registered")
    return shop


ShopAuth = Annotated[Shop, Depends(shop_of)]
