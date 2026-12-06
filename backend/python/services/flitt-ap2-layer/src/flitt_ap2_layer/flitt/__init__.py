"""Flitt adapter: signature, real and simulated gateways, results and named errors."""

from flitt_ap2_layer.flitt.client import FlittClient, FlittGateway, FlittGateways, route_gateways
from flitt_ap2_layer.flitt.models import (
    ChargeOutcome,
    ChargeResult,
    FlittBadAnswer,
    FlittError,
    FlittMode,
    FlittRejected,
    FlittUnknown,
    FlittUnreachable,
    OrderResult,
    ReverseOutcome,
    ReverseResult,
    SavedCard,
    SaveOrder,
    StatusResult,
    new_pay_order_id,
    new_save_order_id,
    simulated_card_order_id,
)
from flitt_ap2_layer.flitt.signature import build_signature, verify_signature
from flitt_ap2_layer.flitt.simulated import SimulatedFlitt

__all__ = [
    "ChargeOutcome",
    "ChargeResult",
    "FlittBadAnswer",
    "FlittClient",
    "FlittError",
    "FlittGateway",
    "FlittGateways",
    "FlittMode",
    "FlittRejected",
    "FlittUnknown",
    "FlittUnreachable",
    "OrderResult",
    "ReverseOutcome",
    "ReverseResult",
    "SaveOrder",
    "SavedCard",
    "SimulatedFlitt",
    "StatusResult",
    "build_signature",
    "new_pay_order_id",
    "new_save_order_id",
    "route_gateways",
    "simulated_card_order_id",
    "verify_signature",
]
