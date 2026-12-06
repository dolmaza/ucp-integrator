"""The one status vocabulary [P3] and the one mapping from row states to it (D3 row 33-44).

Every page and the mock client use these words. `GEORGIAN` holds the Georgian form of
each word (T29) [P10]; `word("ka")` falls back to English only for a key it lacks.
"""

from dataclasses import dataclass
from typing import Literal

type Colour = Literal["cleared", "pending", "refused", "void"]


@dataclass(frozen=True)
class Status:
    key: str
    en: str
    colour: Colour

    def word(self, lang: str = "en") -> str:
        if lang == "ka":
            return GEORGIAN.get(self.key) or self.en
        return self.en


PAID = Status("paid", "Paid", "cleared")
ALLOWED_NOT_PAID = Status("allowed_not_paid", "Allowed, not yet paid", "pending")
WAITING_APPROVAL = Status("waiting_approval", "Waiting for your approval", "pending")
APPROVED_NOT_PAID = Status("approved_not_paid", "Approved, not yet paid", "pending")
REFUSED_BY_YOU = Status("refused_by_you", "Refused by you", "refused")
BLOCKED = Status("blocked", "Blocked", "refused")
DECLINED = Status("declined", "Declined by the bank", "refused")
BEING_CONFIRMED = Status("being_confirmed", "Being confirmed", "pending")
REFUNDED = Status("refunded", "Refunded", "cleared")
PARTLY_REFUNDED = Status("partly_refunded", "Partly refunded", "cleared")
EXPIRED_UNUSED = Status("expired_unused", "Expired unused", "void")

ALL: tuple[Status, ...] = (
    PAID,
    ALLOWED_NOT_PAID,
    WAITING_APPROVAL,
    APPROVED_NOT_PAID,
    REFUSED_BY_YOU,
    BLOCKED,
    DECLINED,
    BEING_CONFIRMED,
    REFUNDED,
    PARTLY_REFUNDED,
    EXPIRED_UNUSED,
)

# Georgian forms [P10], written by T29 for the owner to read once.
GEORGIAN: dict[str, str] = {
    "paid": "გადახდილია",
    "allowed_not_paid": "ნებადართულია, ჯერ არ არის გადახდილი",
    "waiting_approval": "ელოდება თქვენს დადასტურებას",
    "approved_not_paid": "დადასტურებულია, ჯერ არ არის გადახდილი",
    "refused_by_you": "უარყოფილია თქვენ მიერ",
    "blocked": "დაბლოკილია",
    "declined": "ბანკმა უარყო",
    "being_confirmed": "მოწმდება",
    "refunded": "თანხა დაბრუნებულია",
    "partly_refunded": "თანხა ნაწილობრივ დაბრუნებულია",
    "expired_unused": "ვადა ამოიწურა, არ გამოყენებულა",
}


def status_of(
    request_state: str,
    token_state: str | None = None,
    payment_state: str | None = None,
    refunded: int = 0,
) -> Status:
    """The status word of one purchase from its rows.

    `request_state` is `payment_requests.state`; `token_state` is `payment_tokens.state`
    (None when no token was issued); `payment_state` is `payments.state` (None before the
    charge); `refunded` is `payments.refunded`.
    """
    if request_state == "denied":
        return BLOCKED
    if request_state == "refused":
        return REFUSED_BY_YOU
    if request_state == "pending_approval":
        return WAITING_APPROVAL
    if payment_state is not None:
        if payment_state == "charged":
            return PARTLY_REFUNDED if refunded > 0 else PAID
        if payment_state == "refunded":
            return REFUNDED
        if payment_state == "declined":
            return DECLINED
        return BEING_CONFIRMED  # charging, needs_review
    if token_state in {"expired", "released"}:
        return EXPIRED_UNUSED
    if token_state == "redeemed":  # noqa: S105 - a state name, not a secret
        return BEING_CONFIRMED
    return APPROVED_NOT_PAID if request_state == "approved" else ALLOWED_NOT_PAID


_REASONS = {
    "agent.key_mismatch": "A different agent tried to use your limits",
    "transaction_replayed": "This purchase was already requested",
    "payment.allowed_payees": "This shop is not in your limits",
    "checkout.allowed_merchants": "This shop is not in your limits",
}
OTHER_REASON = "Did not match your limits"


def blocked_reason(code: str | None, rule: str | None) -> tuple[str, str | None]:
    """The plain reason of a Blocked row [P3], and the rule name to show in small type
    (None when the reason already says it)."""
    for name in (rule, code):
        if name is not None and name in _REASONS:
            return _REASONS[name], None
    return OTHER_REASON, rule or code
