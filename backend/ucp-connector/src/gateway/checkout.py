"""The checkout assembler. Turns a tool request into a UCP checkout body with the buyer's personal data filled in
from the vault, and turns the merchant's checkouts and orders back into views with no personal data in them.
"""

import hashlib
import json

CONTEXT = {"language": "ka", "currency": "GEL", "address_country": "GE"}


def buyer(email: str, address: dict[str, str]) -> dict:
    return {"email": email, "first_name": address["first_name"], "last_name": address["last_name"], "phone_number": address["phone_number"]}


def destination(address: dict[str, str]) -> dict:
    return {k: v for k, v in address.items() if v}


def create_body(items: list[dict], email: str, address: dict[str, str]) -> dict:
    return {
        "line_items": [{"item": {"id": i["item_id"]}, "quantity": i["quantity"]} for i in items],
        "buyer": buyer(email, address),
        "context": CONTEXT,
        "fulfillment": {"methods": [{"type": "shipping", "destinations": [destination(address)]}]},
    }


def update_body(items: list[dict], email: str, address: dict[str, str], option_id: str | None, group_id: str | None,
                discount_codes: list[str] | None) -> dict:
    """Full PUT replacement for UCP Update Checkout."""
    body = create_body(items, email, address)
    if discount_codes is not None:
        body["discounts"] = {"codes": discount_codes}
    if option_id is not None:
        body["fulfillment"] = {"methods": [{
            "type": "shipping",
            "destinations": [destination(address)],
            "groups": [{"id": group_id, "selected_option_id": option_id}],
        }]}
    return body


def shipping_group(raw: dict) -> dict | None:
    for method in (raw.get("fulfillment") or {}).get("methods") or []:
        if method.get("type") == "shipping" and method.get("groups"):
            return method["groups"][0]
    return None


def option_price(option: dict) -> int:
    return next((int(t["amount"]) for t in option.get("totals") or [] if t.get("type") == "total"), 0)


def total(raw: dict) -> int:
    return next((int(t["amount"]) for t in raw.get("totals") or [] if t.get("type") == "total"), 0)


def content_hash(raw: dict) -> str:
    """A hash over what the buyer approves: items, quantities, prices, totals, delivery and discounts.

    Taken from the verified merchant response. Fields that carry no commercial meaning are left out so an unchanged
    checkout hashes the same on every fetch.
    """
    group = shipping_group(raw) or {}
    selected = next((o for o in group.get("options") or [] if o.get("id") == group.get("selected_option_id")), None)
    basis = {
        "id": raw.get("id"),
        "currency": raw.get("currency"),
        "line_items": [(li["item"]["id"], li["item"].get("price"), li["quantity"], li.get("totals")) for li in raw.get("line_items") or []],
        "totals": raw.get("totals"),
        "fulfillment": (selected or {}).get("id"),
        "fulfillment_totals": (selected or {}).get("totals"),
        "discounts": (raw.get("discounts") or {}).get("applied"),
    }
    return hashlib.sha256(json.dumps(basis, sort_keys=True, ensure_ascii=False).encode()).hexdigest()


def view(raw: dict, address_label: str) -> dict:
    """The PII-free checkout view for tool results, the offer card and the offer page. Buyer, destinations and links are dropped."""
    currency = raw.get("currency", "GEL")

    def amount(value) -> dict:
        value = int(value)
        return {"amount": value, "currency": currency, "display": f"{value / 100:.2f} {currency}"}

    group = shipping_group(raw) or {}
    discounts = raw.get("discounts") or {}
    return {
        "checkout_id": raw["id"],
        "status": raw.get("status"),
        "currency": currency,
        "line_items": [
            {
                "line_item_id": li["id"],
                "item_id": li["item"]["id"],
                "untrusted": {"title": _text(li["item"].get("title"))},
                "quantity": li["quantity"],
                "unit_price": amount(li["item"].get("price", 0)),
                "line_total": amount(next((t["amount"] for t in li.get("totals") or [] if t["type"] == "total"), 0)),
            }
            for li in raw.get("line_items") or []
        ],
        "totals": {t["type"]: amount(t["amount"]) for t in raw.get("totals") or []},
        "fulfillment_options": [
            {
                "id": o["id"],
                "untrusted": {"title": _text(o.get("title")), "description": _text((o.get("description") or {}).get("plain"))},
                "price": amount(next((t["amount"] for t in o.get("totals") or [] if t["type"] == "total"), 0)),
            }
            for o in group.get("options") or []
        ],
        "selected_fulfillment_option_id": group.get("selected_option_id"),
        "discounts": {
            "codes": [_text(c) for c in discounts.get("codes") or []],
            "applied": [
                {"untrusted": {"title": _text(d.get("title"))}, "amount": amount(d["amount"])}
                for d in discounts.get("applied") or []
            ],
        },
        "address_label": address_label,
        "untrusted_merchant_messages": [
            {"type": m.get("type"), "code": m.get("code"), "severity": m.get("severity"), "content": _text(m.get("content"))}
            for m in raw.get("messages") or []
        ],
    }


def _text(value) -> str:
    return str(value or "")


def offers_handler(raw: dict, handler_id: str) -> bool:
    """Whether the checkout's `ucp.payment_handlers` lists a handler instance with this id."""
    handlers = (raw.get("ucp") or {}).get("payment_handlers") or {}
    return any(d.get("id") == handler_id for declarations in handlers.values() for d in declarations or [])


def order_view(raw: dict) -> dict:
    """The PII-free order view: lines, shipment events and adjustments. The delivery expectation (an address) is dropped."""
    return {
        "order_id": raw["id"],
        "label": raw.get("label"),
        "permalink_url": raw.get("permalink_url"),
        "line_items": [
            {"untrusted": {"title": _text(li["item"].get("title"))}, "quantity": (li.get("quantity") or {}).get("total"), "status": li.get("status")}
            for li in raw.get("line_items") or []
        ],
        "events": [
            {"type": e.get("type"), "occurred_at": e.get("occurred_at"), "tracking_url": e.get("tracking_url")}
            for e in (raw.get("fulfillment") or {}).get("events") or []
        ],
        "adjustments": [{"type": a.get("type"), "status": a.get("status")} for a in raw.get("adjustments") or []],
    }
