"""The stand-in gateway: two shops on one server, picked by the `Host` header.

It serves the smallest UCP profile that carries `keys[]` at `/.well-known/ucp` (the
registry's `gateway_profile_url`) and creates UCP-shaped checkouts at
`POST /checkout-sessions`, signed as the real gateway signs them: a detached ES256 JWS
over the JCS checkout without `ap2`, header `{"alg":"ES256","kid":<thumbprint>}`
[D4 row 22, CONTRACTS.md 8.2]. One key per shop, created under the data directory on
first use, so `serve` and a scenario run in another process see the same keys.
"""

import secrets
from pathlib import Path
from typing import Any

from starlette.applications import Starlette
from starlette.requests import Request
from starlette.responses import JSONResponse
from starlette.routing import Route

from ap2_mandates import checkout_jwt, keys
from ap2_mandates.keys import Jwk
from mock_client.settings import SHOP_A, SHOP_B

UCP_VERSION = "2026-08-25"
SHOP_NAMES = {SHOP_A: "Shop A", SHOP_B: "Shop B"}
CURRENCY = "GEL"


class GatewayKeys:
    """One private ES256 key per stand-in shop, kept as `<data_dir>/gateway/<host>.jwk`."""

    def __init__(self, data_dir: Path) -> None:
        self.folder = data_dir / "gateway"

    def key(self, host: str) -> Jwk:
        """The shop's private key; KeyError for a host that is not a stand-in shop."""
        if host not in SHOP_NAMES:
            raise KeyError(host)
        return keys.load_or_create(self.folder / f"{host}.jwk")

    def profile(self, host: str) -> dict[str, Any]:
        """The smallest UCP profile with `keys[]` [D4 row 22]."""
        return {
            "ucp": {
                "version": UCP_VERSION,
                "capabilities": [{"name": "dev.ucp.shopping.checkout", "version": UCP_VERSION}],
            },
            "keys": [keys.public_jwk(self.key(host), with_kid=True)],
        }


def build_checkout(
    host: str, base_url: str, lines: list[dict[str, Any]], key: Jwk
) -> dict[str, Any]:
    """A UCP-shaped checkout for `lines` (`{"id", "title", "price", "quantity"}`, prices
    in minor units) with `ap2.merchant_authorization` signed by `key`.

    It carries what the layer checks: `currency`, item titles, and a `totals` entry of
    type `total` equal to the sum [part 02 rows 11 and 12, R8(c)]. The merchant is the
    registry entry whose id is `host`.
    """
    line_items = []
    total = 0
    for number, line in enumerate(lines, start=1):
        amount = int(line["price"]) * int(line["quantity"])
        total += amount
        line_items.append(
            {
                "id": f"li_{number}",
                "quantity": int(line["quantity"]),
                "item": {"id": line["id"], "title": line["title"], "price": int(line["price"])},
                "totals": [
                    {"type": "subtotal", "amount": amount},
                    {"type": "total", "amount": amount},
                ],
            }
        )
    checkout: dict[str, Any] = {
        "ucp": {
            "version": UCP_VERSION,
            "capabilities": [{"name": "dev.ucp.shopping.checkout", "version": UCP_VERSION}],
        },
        "id": f"chk_{secrets.token_hex(8)}",
        "status": "ready_for_complete",
        "currency": CURRENCY,
        "merchant": {"id": host, "name": SHOP_NAMES[host], "website": base_url},
        "line_items": line_items,
        "totals": [{"type": "subtotal", "amount": total}, {"type": "total", "amount": total}],
    }
    authorization = checkout_jwt.sign_merchant_authorization(checkout, key)
    return checkout | {"ap2": {"merchant_authorization": authorization}}


def create_gateway_app(data_dir: Path) -> Starlette:
    """The stand-in gateway's ASGI app; `python -m mock_client serve` runs it."""
    store = GatewayKeys(data_dir)

    def shop_of(request: Request) -> str | None:
        host = request.url.hostname or ""
        return host if host in SHOP_NAMES else None

    async def profile(request: Request) -> JSONResponse:
        host = shop_of(request)
        if host is None:
            return _not_a_shop()
        return JSONResponse(store.profile(host))

    async def create_checkout(request: Request) -> JSONResponse:
        host = shop_of(request)
        if host is None:
            return _not_a_shop()
        try:
            body = await request.json()
            lines = [_line(entry) for entry in body["line_items"]]
        except (ValueError, KeyError, TypeError):
            return JSONResponse({"error": "line_items: [{id, title, price, quantity}]"}, 400)
        if not lines:
            return JSONResponse({"error": "line_items is empty"}, 400)
        base_url = f"{request.url.scheme}://{request.url.netloc}"
        return JSONResponse(build_checkout(host, base_url, lines, store.key(host)), 201)

    return Starlette(
        routes=[
            Route("/.well-known/ucp", profile, methods=["GET"]),
            Route("/checkout-sessions", create_checkout, methods=["POST"]),
        ]
    )


def _line(entry: dict[str, Any]) -> dict[str, Any]:
    """One requested line, UCP style: `{"item": {"id", "title", "price"}, "quantity"}`."""
    item = entry["item"]
    price, quantity = item["price"], entry["quantity"]
    if not isinstance(price, int) or not isinstance(quantity, int) or price < 1 or quantity < 1:
        raise ValueError("price and quantity must be positive integers")
    return {
        "id": str(item["id"]),
        "title": str(item["title"]),
        "price": price,
        "quantity": quantity,
    }


def _not_a_shop() -> JSONResponse:
    return JSONResponse({"error": f"unknown host; use {SHOP_A} or {SHOP_B}"}, 404)
