"""Row builders for the home and audit page tests: they write the frozen schema directly,
so the tests do not depend on the tasks that write these rows in the app."""

import json
from itertools import count
from typing import Any

from ap2_mandates import b64
from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db.schema import (
    cards,
    flags,
    mandate_sets,
    payment_requests,
    payment_tokens,
    payments,
    proposals,
    refunds,
)

SHOP_A = "mock-gateway-a.localhost"
AGENT_KID = "ab12cd34ef56gh78ij90"


def checkout_jwt(total: int, titles: list[str], currency: str = "GEL") -> str:
    """A checkout JWT shaped like the gateway's (UCP checkout payload). The signature part
    is a placeholder: the home page only reads the payload of the stored JWT."""
    payload = {
        "id": "chk_test",
        "currency": currency,
        "line_items": [
            {"id": f"li_{n}", "quantity": 1, "item": {"id": f"it_{n}", "title": title}}
            for n, title in enumerate(titles)
        ],
        "totals": [{"type": "subtotal", "amount": total}, {"type": "total", "amount": total}],
    }
    header = b64.encode(json.dumps({"alg": "ES256", "kid": "k"}).encode())
    return f"{header}.{b64.encode(json.dumps(payload).encode())}.c2ln"


class Seed:
    """Insert rows with sensible defaults; every id is unique per test."""

    def __init__(self, ctx: AppContext) -> None:
        self.ctx = ctx
        self.numbers = count(1)

    def _n(self) -> int:
        return next(self.numbers)

    async def _insert(self, table: Any, values: dict[str, Any]) -> None:
        async with self.ctx.engines.write.begin() as conn:
            await conn.execute(table.insert().values(**values))

    async def card(self, *, simulated: bool = True, masked: str = "444455XXXXXX1111") -> str:
        card_id = f"card_{self._n()}"
        await self._insert(
            cards,
            {
                "id": card_id,
                "flitt_order_id": f"sim-{card_id}",
                "state": "saved",
                "rectoken": "sim-secret-rectoken-value",
                "masked_card": masked,
                "card_type": "VISA",
                "simulated": int(simulated),
                "created_at": self.ctx.clock(),
                "saved_at": self.ctx.clock(),
            },
        )
        return card_id

    async def proposal(self, *, state: str = "proposed", **limits: Any) -> str:
        proposal_id = f"lp_{self._n()}"
        now = self.ctx.clock()
        body = {"currency": "GEL", "amount_max": 10000, "shop_ids": [SHOP_A], **limits}
        await self._insert(
            proposals,
            {
                "id": proposal_id,
                "agent_kid": AGENT_KID,
                "agent_jwk": "{}",
                "kind": "general",
                "limits": json.dumps(body),
                "state": state,
                "created_at": now,
                "expires_at": now + 1800,
            },
        )
        return proposal_id

    async def mandate_set(
        self,
        *,
        budget_max: int | None = 20000,
        spent: int = 0,
        reserved: int = 0,
        exp_in: int = 7 * 86400,
        **limits: Any,
    ) -> str:
        n = self._n()
        set_id = f"ms_{n}"
        proposal_id = await self.proposal(state="confirmed", budget_max=budget_max, **limits)
        now = self.ctx.clock()
        await self._insert(
            mandate_sets,
            {
                "id": set_id,
                "proposal_id": proposal_id,
                "kind": "general",
                "agent_kid": AGENT_KID,
                "agent_jwk": "{}",
                "open_checkout": "open-checkout-mandate-text",
                "open_checkout_digest": f"ocd{n}",
                "open_payment": "open-payment-mandate-text",
                "open_payment_jwt_digest": f"opd{n}",
                "currency": "GEL",
                "budget_max": budget_max,
                "spent": spent,
                "reserved": reserved,
                "state": "active",
                "exp": now + exp_in,
                "created_at": now,
            },
        )
        return set_id

    async def request(
        self,
        set_id: str | None,
        state: str,
        *,
        total: int = 5000,
        titles: list[str] | None = None,
        jwt: str | None = None,
        deny_code: str | None = None,
        deny_rule: str | None = None,
        shop_id: str | None = SHOP_A,
        age: int = 0,
    ) -> str:
        n = self._n()
        request_id = f"pr_{n}"
        now = self.ctx.clock()
        await self._insert(
            payment_requests,
            {
                "id": request_id,
                "mandate_set_id": set_id,
                "agent_kid": AGENT_KID,
                "shop_id": shop_id,
                "transaction_id": f"txn{n}",
                "checkout_jwt": jwt or checkout_jwt(total, titles or ["Green tea"]),
                "amount": total,
                "currency": "GEL",
                "state": state,
                "deny_code": deny_code,
                "deny_rule": deny_rule,
                "live": int(state not in {"denied", "refused"}),
                "idem_key": f"idem{n}",
                "request_hash": "h",
                "created_at": now - age,
                "approval_expires_at": now + 900 if state == "pending_approval" else None,
            },
        )
        return request_id

    async def token(self, request_id: str, card_id: str, state: str, amount: int = 5000) -> str:
        token_id = f"{self._n():064x}"
        now = self.ctx.clock()
        await self._insert(
            payment_tokens,
            {
                "id": token_id,
                "token_clear": "ap2t_secret" if state == "issued" else None,
                "payment_request_id": request_id,
                "shop_id": SHOP_A,
                "transaction_id": f"tx-{token_id}",
                "amount": amount,
                "currency": "GEL",
                "card_id": card_id,
                "state": state,
                "issued_at": now,
                "expires_at": now + 600,
            },
        )
        return token_id

    async def payment(
        self,
        request_id: str,
        set_id: str,
        token_id: str,
        card_id: str,
        state: str,
        *,
        amount: int = 5000,
        refunded: int = 0,
        simulated: bool = True,
    ) -> str:
        n = self._n()
        payment_id = f"pay_{n}"
        now = self.ctx.clock()
        await self._insert(
            payments,
            {
                "id": payment_id,
                "token_id": token_id,
                "payment_request_id": request_id,
                "mandate_set_id": set_id,
                "shop_id": SHOP_A,
                "shop_order_ref": f"order-{n}",
                "card_id": card_id,
                "flitt_order_id": f"gaia26-pay-{n}",
                "amount": amount,
                "currency": "GEL",
                "state": state,
                "refunded": refunded,
                "flitt_payment_id": f"sim_{n}" if simulated else f"8800{n}",
                "rrn": None if simulated else f"RRN{n}",
                "simulated": int(simulated),
                "created_at": now,
                "updated_at": now,
            },
        )
        if refunded:
            await self._insert(
                refunds,
                {
                    "id": f"rf_{n}",
                    "payment_id": payment_id,
                    "amount": refunded,
                    "state": "done",
                    "simulated": int(simulated),
                    "shop_id": SHOP_A,
                    "idem_key": f"ri{n}",
                    "request_hash": "h",
                    "created_at": now,
                },
            )
        return payment_id

    async def purchase(
        self,
        set_id: str,
        card_id: str,
        *,
        request_state: str = "allowed",
        token_state: str = "redeemed",  # noqa: S107 - a state name, not a secret
        payment_state: str | None = None,
        refunded: int = 0,
        simulated: bool = True,
        total: int = 5000,
        titles: list[str] | None = None,
        age: int = 0,
    ) -> str:
        request_id = await self.request(set_id, request_state, total=total, titles=titles, age=age)
        token_id = await self.token(request_id, card_id, token_state, total)
        if payment_state is not None:
            await self.payment(
                request_id,
                set_id,
                token_id,
                card_id,
                payment_state,
                amount=total,
                refunded=refunded,
                simulated=simulated,
            )
        return request_id

    async def arm_decline(self) -> None:
        await self._insert(flags, {"name": "decline_next", "value": "1"})
