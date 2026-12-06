"""The app's Flitt gateways, built once per `AppContext` on first use (D1 row 18).

`gateways(ctx)` returns the same `FlittGateways` for the life of the app, so the one
`SimulatedFlitt` (its in-memory orders and decline switch) is shared by card saves (T13),
charges (T16), refunds, the reconciler (T21) and the demo page (T22). The real client uses
`ctx.http`, which carries the transport given to `create_app` (D4 row 26).
"""

from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.flitt.client import FlittClient, FlittGateways, route_gateways
from flitt_ap2_layer.flitt.simulated import SimulatedFlitt

_CACHE_KEY = "_flitt_gateways"


def build_gateways(ctx: AppContext) -> FlittGateways:
    settings = ctx.settings
    real = FlittClient(
        http=ctx.http,
        base_url=settings.flitt_base_url,
        merchant_id=int(settings.flitt_merchant_id),
        secret_key=settings.flitt_secret_key.get_secret_value(),
        public_base_url=settings.public_base_url,
        callback_base_url=settings.flitt_callback_base_url,
        connect_timeout=settings.flitt_connect_timeout_seconds,
        read_timeout=settings.flitt_read_timeout_seconds,
    )
    return route_gateways(
        card_mode=settings.flitt_card_mode,
        charge_mode=settings.flitt_charge_mode,
        refund_mode=settings.flitt_refund_mode,
        real=real,
        simulated=SimulatedFlitt(),
    )


def gateways(ctx: AppContext) -> FlittGateways:
    """The app's gateways, built on first call and kept on the context."""
    store = vars(ctx)
    found = store.get(_CACHE_KEY)
    if isinstance(found, FlittGateways):
        return found
    built = build_gateways(ctx)
    store[_CACHE_KEY] = built
    return built
