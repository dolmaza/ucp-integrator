"""What the agent can do, as one service: search the merchant, prepare up to three options, and complete the one the
shopper accepts. The merchant's PSP charges; the gateway hands over the card's payment token.

Tool handlers call it with a user id and get PII-free views back. Merchant text always arrives under an `untrusted`
key. Nothing here lets the agent pay: only `accept`, which the MCP layer exposes to the Accept card and never to the
model.
"""

import asyncio
import hashlib
import json
import re
import secrets
import sqlite3
import uuid
from datetime import UTC, datetime

import httpx2

from gateway import checkout
from gateway.firewall import FirewallBlock, Provenance
from gateway.merchant import MerchantClient, MerchantError
from gateway.vault import Vault

MAX_OPTIONS = 3
# The instance id the UCP integrator gives its wallet-token payment handler.
WALLET_HANDLER_ID = "wallet"


def _now() -> str:
    return datetime.now(UTC).isoformat()


def money(amount: int, currency: str = "GEL") -> dict:
    return {"amount": amount, "currency": currency, "display": f"{amount / 100:.2f} {currency}"}


def money_or_none(amount: int | None, currency: str | None) -> dict | None:
    return None if amount is None else money(amount, currency or "GEL")


def _token_hash(token: str) -> str:
    return hashlib.sha256(token.encode()).hexdigest()


class ShoppingService:
    def __init__(self, db: sqlite3.Connection, vault: Vault, merchant: MerchantClient, provenance: Provenance, public_base_url: str):
        self.db = db
        self.vault = vault
        self.merchant = merchant
        self.provenance = provenance
        self.public = public_base_url.rstrip("/")

    def shopping_context(self, user_id: str) -> dict:
        return {
            "addresses": self.vault.address_labels(user_id),
            "cards": [{"label": c["label"], "default": c["default"]} for c in self.vault.cards(user_id)],
        }

    # Catalog --------------------------------------------------------------------------------------------------------

    async def search(self, user_id: str, query: str, categories: list[str] | None, min_price: int | None, max_price: int | None) -> dict:
        filters: dict = {}
        if categories:
            filters["categories"] = categories
        if min_price is not None or max_price is not None:
            filters["price"] = {k: v for k, v in (("min", min_price), ("max", max_price)) if v is not None}
        answer = await self.merchant.search(query, filters or None)
        return {"products": [self._product(user_id, p, detail=False) for p in answer.get("products") or []]}

    async def product(self, user_id: str, product_id: str) -> dict:
        response = await self.merchant.get_product(product_id)
        return self._product(user_id, response["product"], detail=True)

    def _product(self, user_id: str, product: dict, detail: bool) -> dict:
        product_id = str(product["id"])
        self.provenance.record(user_id, "item", product_id)
        variants = []
        for variant in product.get("variants") or []:
            self.provenance.record(user_id, "item", str(variant["id"]))
            view = {
                "variant_id": str(variant["id"]),
                "untrusted": {"title": str(variant.get("title") or "")},
                "price": money(int(variant["price"]["amount"]), variant["price"]["currency"]),
                "available": bool((variant.get("availability") or {}).get("available", False)),
            }
            if detail and variant.get("list_price"):
                view["list_price"] = money(int(variant["list_price"]["amount"]), variant["list_price"]["currency"])
            variants.append(view)
        low = (product.get("price_range") or {}).get("min") or {"amount": min(v["price"]["amount"] for v in variants), "currency": "GEL"}
        view = {
            "product_id": product_id,
            "untrusted": {"title": str(product.get("title") or ""), "description": str((product.get("description") or {}).get("plain") or "")},
            "price": money(int(low["amount"]), low["currency"]),
            "available": any(v["available"] for v in variants),
            "categories": [str(c.get("value")) for c in product.get("categories") or [] if c.get("value")],
            "variants": variants,
        }
        if detail:
            view["media"] = [m["url"] for m in product.get("media") or [] if str(m.get("url", "")).startswith("https://")]
        return view

    # Offers ---------------------------------------------------------------------------------------------------------

    async def propose_options(self, user_id: str, options: list[dict], address_label: str | None, card_label: str | None
                              ) -> tuple[dict, dict[int, str]]:
        """Prepares a ready checkout per option at the merchant.

        Returns the offer view and, separately, each valid option's one-time accept token. The tokens go only to the
        Accept card, never into the model's context.
        """
        if not 1 <= len(options) <= MAX_OPTIONS:
            raise FirewallBlock("invalid_options", f"Propose between 1 and {MAX_OPTIONS} options.")
        for option in options:
            self.provenance.require(user_id, "item", option["item_id"])
            codes = option.get("discount_codes") or []
            if not all(re.fullmatch(r"[A-Za-z0-9_-]{1,32}", c) for c in codes):
                raise FirewallBlock("invalid_discount_code", "Discount codes are letters, digits, '-' and '_' only.")
        address = self.vault.address(user_id, address_label)
        card = self.vault.card_token(user_id, card_label)
        if address is None:
            raise FirewallBlock("unknown_address_label" if address_label else "no_default_address", "Use an address label from get_shopping_context.")
        if card is None:
            raise FirewallBlock("unknown_card_label" if card_label else "no_default_card", "Use a card label from get_shopping_context.")
        email = self.vault.email(user_id)
        prepared = await asyncio.gather(*(self._prepare(option, email, address) for option in options))

        valid = [p for p in prepared if p["status"] == "valid"]
        dropped = [{"option": i + 1, "item_id": p["item_id"], "reason": p["reason"]} for i, p in enumerate(prepared) if p["status"] != "valid"]
        await self._cancel_all([p["checkout_id"] for p in prepared if p["status"] != "valid" and p.get("checkout_id")])
        if not valid:
            return {"offer": None, "dropped": dropped}, {}

        offer_id = f"ofr_{uuid.uuid4().hex[:16]}"
        self.db.execute(
            "INSERT INTO offers (id, user_id, address_label, card_label, status, dropped, created_at) VALUES (?, ?, ?, ?, 'pending', ?, ?)",
            (offer_id, user_id, address[0], card[0], json.dumps(dropped, ensure_ascii=False), _now()),
        )
        tokens = {}
        for idx, p in enumerate(valid, start=1):
            tokens[idx] = secrets.token_urlsafe(24)
            self.db.execute(
                "INSERT INTO offer_options (offer_id, idx, checkout_id, why, view, total, currency, checkout_hash, token_hash, status)"
                " VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, 'valid')",
                (offer_id, idx, p["checkout_id"], p["why"], json.dumps(p["view"], ensure_ascii=False), p["total"], p["currency"], p["hash"],
                 _token_hash(tokens[idx])),
            )
        self.provenance.record(user_id, "offer", offer_id)
        return self.offer(user_id, offer_id), tokens

    async def _prepare(self, option: dict, email: str, address: tuple[str, dict]) -> dict:
        label, details = address
        base = {"item_id": option["item_id"], "why": str(option.get("why", ""))[:300]}
        items = [{"item_id": option["item_id"], "quantity": option["quantity"]}]
        try:
            raw = await self.merchant.create_checkout(checkout.create_body(items, email, details))
            base["checkout_id"] = raw["id"]
            group = checkout.shipping_group(raw) or {}
            offered = group.get("options") or []
            chosen = option.get("fulfillment_option_id")
            if chosen and chosen not in {o["id"] for o in offered}:
                return base | {"status": "dropped", "reason": "unknown_fulfillment_option"}
            if not chosen and offered:
                chosen = min(offered, key=checkout.option_price)["id"]
            if chosen or option.get("discount_codes"):
                raw = await self.merchant.update_checkout(raw["id"], checkout.update_body(
                    items, email, details, chosen, group.get("id"), option.get("discount_codes") or None
                ))
        except MerchantError as error:
            return base | {"status": "dropped", "reason": error.code}
        if raw.get("status") != "ready_for_complete":
            return base | {"status": "dropped", "reason": "not_ready"}
        if not checkout.offers_handler(raw, WALLET_HANDLER_ID):
            return base | {"status": "dropped", "reason": "no_wallet_payment"}
        return base | {"status": "valid", "view": checkout.view(raw, label), "total": checkout.total(raw),
                       "currency": raw.get("currency", "GEL"), "hash": checkout.content_hash(raw)}

    async def _cancel_all(self, checkout_ids: list[str]) -> None:
        for checkout_id in checkout_ids:
            try:
                await self.merchant.cancel_checkout(checkout_id)
            except Exception:  # noqa: BLE001, S110 - best effort; the merchant expires it anyway
                pass

    def offer(self, user_id: str, offer_id: str) -> dict:
        row = self.db.execute("SELECT * FROM offers WHERE id = ? AND user_id = ?", (offer_id, user_id)).fetchone()
        if row is None:
            raise FirewallBlock("unknown_id", f"offer {offer_id!r} is not in this account.")
        options = self.db.execute("SELECT * FROM offer_options WHERE offer_id = ? ORDER BY idx", (offer_id,)).fetchall()
        purchase = self.db.execute("SELECT id FROM purchases WHERE offer_id = ? ORDER BY created_at DESC LIMIT 1", (offer_id,)).fetchone()
        return {
            "offer_id": offer_id,
            "status": row["status"],
            "address_label": row["address_label"],
            "card_label": row["card_label"],
            "options": [
                {"option": o["idx"], "status": o["status"], "why": o["why"], "total": money(o["total"], o["currency"]),
                 "checkout": json.loads(o["view"])}
                for o in options
            ],
            "dropped": json.loads(row["dropped"]),
            "purchase": self.purchase_outcome(user_id, purchase["id"]) if purchase else None,
            "review_url": f"{self.public}/offers/{offer_id}",
        }

    async def accept(self, user_id: str, offer_id: str, option_idx: int, token: str | None) -> tuple[dict, dict[int, str]]:
        """The shopper's Accept. Re-fetches the checkout; if anything they saw changed, nothing is charged and the option
        is re-issued with a new token. Otherwise the merchant completes it with the card's payment token.

        `token` is None only for the platform page, whose login and CSRF check stand in for it.
        """
        offer = self.db.execute("SELECT * FROM offers WHERE id = ? AND user_id = ?", (offer_id, user_id)).fetchone()
        if offer is None:
            raise FirewallBlock("unknown_id", f"offer {offer_id!r} is not in this account.")
        option = self.db.execute("SELECT * FROM offer_options WHERE offer_id = ? AND idx = ?", (offer_id, option_idx)).fetchone()
        if option is None:
            raise FirewallBlock("unknown_option", "That option is not part of this offer.")
        settled = self.db.execute(
            "SELECT 1 FROM purchases WHERE offer_id = ? AND option_idx = ? AND status IN ('paid', 'requires_action')",
            (offer_id, option_idx),
        ).fetchone()
        if settled:
            return {"outcome": "already_accepted", "offer": self.offer(user_id, offer_id)}, {}
        if offer["status"] != "pending":
            raise FirewallBlock("offer_closed", f"This offer is {offer['status']}.")
        if token is not None and (option["token_hash"] is None or not secrets.compare_digest(_token_hash(token), option["token_hash"])):
            raise FirewallBlock("bad_accept_token", "This Accept did not come from the offer card.")

        raw = await self.merchant.get_checkout(option["checkout_id"])
        if checkout.content_hash(raw) != option["checkout_hash"] or checkout.total(raw) != option["total"]:
            new_token = secrets.token_urlsafe(24)
            self.db.execute(
                "UPDATE offer_options SET view = ?, total = ?, checkout_hash = ?, token_hash = ?, status = 'changed'"
                " WHERE offer_id = ? AND idx = ?",
                (json.dumps(checkout.view(raw, offer["address_label"]), ensure_ascii=False), checkout.total(raw), checkout.content_hash(raw),
                 _token_hash(new_token), offer_id, option_idx),
            )
            return {"outcome": "changed", "offer": self.offer(user_id, offer_id)}, {option_idx: new_token}
        # A completed checkout is one whose /complete answer was lost; completing again returns the same order.
        if raw.get("status") not in ("ready_for_complete", "completed"):
            raise FirewallBlock("checkout_not_ready", "The shop no longer has this checkout ready; ask for new options.")

        self.db.execute("UPDATE offer_options SET token_hash = NULL WHERE offer_id = ? AND idx = ?", (offer_id, option_idx))
        purchase_id = f"pur_{uuid.uuid4().hex[:16]}"
        self.db.execute(
            "INSERT INTO purchases (id, user_id, offer_id, option_idx, checkout_id, card_label, status, total, currency, created_at, updated_at)"
            " VALUES (?, ?, ?, ?, ?, ?, 'pending', ?, ?, ?, ?)",
            (purchase_id, user_id, offer_id, option_idx, option["checkout_id"], offer["card_label"], option["total"], option["currency"],
             _now(), _now()),
        )
        self.provenance.record(user_id, "purchase", purchase_id)
        await self._complete(user_id, purchase_id)
        status = self.db.execute("SELECT status FROM purchases WHERE id = ?", (purchase_id,)).fetchone()["status"]
        if status in ("paid", "requires_action"):
            self.db.execute("UPDATE offers SET status = 'accepted', decided_at = ? WHERE id = ?", (_now(), offer_id))
            others = self.db.execute("SELECT checkout_id FROM offer_options WHERE offer_id = ? AND idx != ?", (offer_id, option_idx))
            await self._cancel_all([o["checkout_id"] for o in others.fetchall()])
            return {"outcome": status, "offer": self.offer(user_id, offer_id)}, {}
        # A declined or failed payment leaves the offer open, with a fresh token on this option. The merchant keeps the
        # order it placed, so completing again pays for that same order.
        new_token = secrets.token_urlsafe(24)
        self.db.execute("UPDATE offer_options SET token_hash = ? WHERE offer_id = ? AND idx = ?", (_token_hash(new_token), offer_id, option_idx))
        return {"outcome": status, "offer": self.offer(user_id, offer_id)}, {option_idx: new_token}

    async def reject(self, user_id: str, offer_id: str) -> dict:
        row = self.db.execute("SELECT status FROM offers WHERE id = ? AND user_id = ?", (offer_id, user_id)).fetchone()
        if row is None:
            raise FirewallBlock("unknown_id", f"offer {offer_id!r} is not in this account.")
        if row["status"] == "pending":
            self.db.execute("UPDATE offers SET status = 'rejected', decided_at = ? WHERE id = ?", (_now(), offer_id))
            self.db.execute("UPDATE offer_options SET token_hash = NULL WHERE offer_id = ?", (offer_id,))
            options = self.db.execute("SELECT checkout_id FROM offer_options WHERE offer_id = ?", (offer_id,)).fetchall()
            await self._cancel_all([o["checkout_id"] for o in options])
        return self.offer(user_id, offer_id)

    def offers(self, user_id: str, limit: int = 50) -> list[dict]:
        rows = self.db.execute("SELECT id FROM offers WHERE user_id = ? ORDER BY created_at DESC LIMIT ?", (user_id, limit)).fetchall()
        return [self.offer(user_id, r["id"]) for r in rows]

    # Payment --------------------------------------------------------------------------------------------------------

    def _set(self, purchase_id: str, **fields) -> None:
        fields["updated_at"] = _now()
        self.db.execute(f"UPDATE purchases SET {', '.join(f'{k} = ?' for k in fields)} WHERE id = ?", (*fields.values(), purchase_id))

    async def _complete(self, user_id: str, purchase_id: str) -> None:
        """Completes the checkout at the merchant with the card's token. Runs only after the shopper's Accept."""
        row = self.db.execute("SELECT * FROM purchases WHERE id = ?", (purchase_id,)).fetchone()
        card = self.vault.card_token(user_id, row["card_label"])
        if card is None:
            self._set(purchase_id, status="failed", reason="card_deleted")
            return
        instrument = {"id": f"instr_{purchase_id}", "handler_id": WALLET_HANDLER_ID, "type": "card", "selected": True,
                      "credential": {"type": "token", "token": card[1]}}
        try:
            raw = await self.merchant.complete_checkout(row["checkout_id"], {"payment": {"instruments": [instrument]}}, idempotency_key=purchase_id)
        except MerchantError as error:
            self._set(purchase_id, status="failed", reason=error.code)
            return
        except httpx2.HTTPError:
            self._set(purchase_id, status="failed", reason="merchant_unreachable")
            return
        if raw.get("status") == "completed":
            order = raw.get("order") or {}
            self._set(purchase_id, status="paid", order_id=order.get("id"), order_label=order.get("label"), order_url=order.get("permalink_url"))
        elif raw.get("status") == "requires_escalation":
            self._set(purchase_id, status="requires_action", continue_url=raw.get("continue_url"))
        else:
            error = next((m for m in raw.get("messages") or [] if m.get("type") == "error"), {})
            declined = error.get("code") == "payment_failed"
            self._set(purchase_id, status="declined" if declined else "failed",
                      reason=str(error.get("content") or "") if declined else str(error.get("code") or "not_completed"))

    # Purchases ------------------------------------------------------------------------------------------------------

    def purchase_outcome(self, user_id: str, purchase_id: str) -> dict:
        row = self.db.execute("SELECT * FROM purchases WHERE id = ? AND user_id = ?", (purchase_id, user_id)).fetchone()
        if row is None:
            raise FirewallBlock("unknown_id", f"purchase {purchase_id!r} is not in this account.")
        result: dict = {"purchase_id": purchase_id, "status": row["status"], "offer_id": row["offer_id"], "option": row["option_idx"],
                        "total": money_or_none(row["total"], row["currency"]), "card_label": row["card_label"], "created_at": row["created_at"]}
        if row["status"] == "requires_action":
            result["continue_url"] = row["continue_url"]
        elif row["status"] == "paid":
            result["order"] = {"order_id": row["order_id"], "label": row["order_label"], "permalink_url": row["order_url"]}
        elif row["reason"]:
            result["reason"] = row["reason"]
        return result

    async def purchase_status(self, user_id: str, purchase_id: str) -> dict:
        """The purchase, with the merchant's live order (fulfillment events, cancellations, refunds) once it is paid."""
        self.provenance.require(user_id, "purchase", purchase_id)
        result = self.purchase_outcome(user_id, purchase_id)
        if result["status"] == "paid" and result["order"]["order_id"]:
            try:
                result["order"] = checkout.order_view(await self.merchant.get_order(result["order"]["order_id"]))
            except (MerchantError, httpx2.HTTPError):
                pass  # the stored order id and link still answer
        return result

    def purchases(self, user_id: str, limit: int = 20) -> list[dict]:
        rows = self.db.execute("SELECT id FROM purchases WHERE user_id = ? ORDER BY created_at DESC LIMIT ?", (user_id, limit)).fetchall()
        return [self.purchase_outcome(user_id, r["id"]) for r in rows]
