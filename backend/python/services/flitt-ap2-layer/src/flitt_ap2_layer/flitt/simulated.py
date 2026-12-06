"""The simulated Flitt gateway: same interface, no network, every result has `simulated=True`.

Behaviour (spec part 03, 10.5; decision D2 row 5):
- a card save stores the card at once: `card` is set on the answer, the rectoken is
  `sim-<random>`, and a status read of the order answers `approved` with the same card;
- a charge approves with `payment_id` `sim_<uuid hex>`, unless the decline switch was armed,
  in which case that one charge is declined and the switch disarms;
- a reversal is `done`; a repeat with the same `reverse_id` returns the first answer;
- a status read of an order this gateway never saw answers `not_found`.
State lives in memory and is lost on restart.
"""

import secrets
import uuid
from dataclasses import dataclass, replace

import structlog

from flitt_ap2_layer.flitt.models import (
    CURRENCY,
    SAVE_AMOUNT,
    ChargeOutcome,
    OrderResult,
    ReverseOutcome,
    ReverseResult,
    SavedCard,
    SaveOrder,
)

log = structlog.get_logger()

SIMULATED_MASKED_CARD = "444455XXXXXX1111"


@dataclass(slots=True)
class _Order:
    result: OrderResult
    reversals: dict[str, ReverseResult]


class SimulatedFlitt:
    """A `FlittGateway` that never leaves the process."""

    def __init__(self) -> None:
        self._orders: dict[str, _Order] = {}
        self._decline_next = False

    def arm_decline(self) -> None:
        """Decline the next simulated charge (once)."""
        self._decline_next = True

    @property
    def decline_armed(self) -> bool:
        return self._decline_next

    async def create_save_order(self, order_id: str) -> SaveOrder:
        card = SavedCard(
            rectoken=f"sim-{secrets.token_urlsafe(16)}",
            masked_card=SIMULATED_MASKED_CARD,
            rectoken_lifetime=None,
        )
        self._orders[order_id] = _Order(
            OrderResult(
                order_id=order_id,
                outcome=ChargeOutcome.APPROVED,
                order_status="approved",
                amount=SAVE_AMOUNT,
                currency=CURRENCY,
                card=card,
                simulated=True,
            ),
            {},
        )
        log.info("flitt_call", op="save_order", order_id=order_id, outcome="saved", simulated=True)
        return SaveOrder(
            order_id=order_id, checkout_url=None, payment_id=None, simulated=True, card=card
        )

    async def recurring(self, *, order_id: str, amount: int, rectoken: str) -> OrderResult:
        if self._decline_next:
            self._decline_next = False
            result = OrderResult(
                order_id=order_id,
                outcome=ChargeOutcome.DECLINED,
                order_status="declined",
                amount=amount,
                currency=CURRENCY,
                simulated=True,
            )
        else:
            result = OrderResult(
                order_id=order_id,
                outcome=ChargeOutcome.APPROVED,
                order_status="approved",
                amount=amount,
                currency=CURRENCY,
                payment_id=f"sim_{uuid.uuid4().hex}",
                actual_amount=amount,
                simulated=True,
            )
        self._orders[order_id] = _Order(result, {})
        log.info(
            "flitt_call", op="recurring", order_id=order_id, outcome=result.outcome, simulated=True
        )
        return result

    async def status(
        self,
        order_id: str,
        *,
        expected_amount: int | None = None,
        read_timeout: float | None = None,
    ) -> OrderResult:
        order = self._orders.get(order_id)
        if order is None:
            result = OrderResult(
                order_id=order_id,
                outcome=ChargeOutcome.NOT_FOUND,
                order_status=None,
                simulated=True,
            )
        else:
            result = order.result
            if expected_amount is not None and result.amount != expected_amount:
                result = replace(result, outcome=ChargeOutcome.NEEDS_REVIEW, mismatch="amount")
        log.info(
            "flitt_call", op="status", order_id=order_id, outcome=result.outcome, simulated=True
        )
        return result

    async def reverse(self, *, order_id: str, amount: int, reverse_id: str) -> ReverseResult:
        order = self._orders.get(order_id)
        if order is None:
            # A simulated payment from before a restart: the refund still succeeds (spec 10.5).
            order = _Order(
                OrderResult(
                    order_id=order_id,
                    outcome=ChargeOutcome.APPROVED,
                    order_status="approved",
                    simulated=True,
                ),
                {},
            )
            self._orders[order_id] = order
        done = order.reversals.get(reverse_id)
        if done is None:
            total = sum(r.reversal_amount or 0 for r in order.reversals.values()) + amount
            done = ReverseResult(
                order_id=order_id,
                reverse_id=reverse_id,
                outcome=ReverseOutcome.DONE,
                reverse_status="approved",
                reversal_amount=amount,
                simulated=True,
            )
            order.reversals[reverse_id] = done
            charged = order.result.amount
            order.result = replace(
                order.result,
                reversal_amount=total,
                actual_amount=None if charged is None else charged - total,
            )
        log.info(
            "flitt_call", op="reverse", order_id=order_id, outcome=done.outcome, simulated=True
        )
        return done
