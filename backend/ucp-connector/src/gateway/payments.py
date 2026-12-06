"""Sandbox card tokenization. The merchant's PSP charges; the gateway only hands over a payment token.

No real card data exists anywhere: only the sandbox test cards below are accepted, and the number never leaves this
function. The platform stores the token, brand, last four digits and a label.
"""

import secrets

# The integrator's mock shop declines exactly this token and approves any other.
DECLINED_TOKEN = "tok_declined"

TEST_CARDS = {
    "4111111111111111": ("visa", True),
    "5555555555554444": ("mastercard", True),
    "4000000000000002": ("visa", False),
}


class PaymentError(Exception):
    pass


def tokenize(number: str, expiry: str, cvc: str) -> tuple[str, str, str]:
    """(token, brand, last4) for a sandbox test card. Anything else is refused."""
    digits = "".join(c for c in number if c.isdigit())
    if digits not in TEST_CARDS or not cvc.isdigit() or len(cvc) not in (3, 4) or "/" not in expiry:
        raise PaymentError("sandbox_test_cards_only")
    brand, approves = TEST_CARDS[digits]
    return (f"tok_{secrets.token_urlsafe(18)}" if approves else DECLINED_TOKEN), brand, digits[-4:]
