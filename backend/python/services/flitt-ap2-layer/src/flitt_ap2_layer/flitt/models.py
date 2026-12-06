"""Flitt answer models, named errors, outcome mapping and answer parsing.

The parse functions take the raw answer bytes, so a test can feed a saved real answer (T05's
fixtures) straight into them without any HTTP. Fields read here that come from the research
note (docs/research/12-psp-sandbox-details.md) and not yet from a captured answer are listed in
the T04 report.
"""

import json
import re
import uuid
from collections.abc import Mapping
from dataclasses import dataclass, field
from enum import StrEnum
from typing import Literal

from flitt_ap2_layer.flitt.signature import verify_signature

FlittMode = Literal["real", "simulated"]
FLITT_MODES: tuple[FlittMode, ...] = ("real", "simulated")

CURRENCY = "GEL"
ORDER_DESC = "GAIA hackathon demo"
SAVE_AMOUNT = 100
SAVE_LIFETIME_SECONDS = 1800
CALLBACK_PATH = "/flitt/callback"
CARD_RETURN_PATH = "/card/return"
SIMULATED_DECLINE_REASON = "Simulated decline (demo switch)"


def new_save_order_id() -> str:
    """Order id of a card-save order: `gaia26-save-<uuid hex>`."""
    return f"gaia26-save-{uuid.uuid4().hex}"


def new_pay_order_id() -> str:
    """Order id of a charge: `gaia26-pay-<uuid hex>`."""
    return f"gaia26-pay-{uuid.uuid4().hex}"


def simulated_card_order_id(card_id: str) -> str:
    """`flitt_order_id` of a simulated card: `sim-<card id>` (decision D2 row 5)."""
    return f"sim-{card_id}"


# ---------------------------------------------------------------------------
# Named errors. Their text never holds the secret, a saved-card token or a signature.
# ---------------------------------------------------------------------------


class FlittError(Exception):
    """Base of every Flitt adapter error."""


class FlittUnknown(FlittError):
    """No final answer: a timeout, a 5xx, a broken connection after sending, or no answer."""


class FlittBadAnswer(FlittUnknown):
    """Flitt answered, but not with JSON we can read, or with a bad signature.

    A subclass of `FlittUnknown`, because on a charge it is treated as one.
    """


class FlittRejected(FlittError):
    """Flitt answered with a failure and an error code (for example 1013, duplicate order id)."""

    def __init__(self, code: str, message: str) -> None:
        super().__init__(f"Flitt rejected the request: {code} {message}".strip())
        self.code = code
        self.message = message


class FlittUnreachable(FlittError):
    """The connection to Flitt was refused or failed before anything was sent.

    Never raised for a timeout (decision D3 row 18).
    """


# ---------------------------------------------------------------------------
# Outcomes
# ---------------------------------------------------------------------------


class ChargeOutcome(StrEnum):
    """What a charge or status answer means for a payment (spec part 02, section 6.1)."""

    APPROVED = "approved"  # payment `charged`
    DECLINED = "declined"  # payment `declined` (Flitt `declined` or `expired`)
    PENDING = "pending"  # Flitt `created` or `processing`: not final yet
    NOT_FOUND = "not_found"  # status read: the order does not exist (see decision D3 row 47)
    NEEDS_REVIEW = "needs_review"  # unknown status, or `order_id` or `amount` differs


class ReverseOutcome(StrEnum):
    """Refund state from Flitt's `reverse_status` (decision D3 row 48)."""

    DONE = "done"
    FAILED = "failed"
    PENDING = "pending"
    UNKNOWN = "unknown"


_ORDER_STATUS_OUTCOMES: dict[str, ChargeOutcome] = {
    "approved": ChargeOutcome.APPROVED,
    "declined": ChargeOutcome.DECLINED,
    "expired": ChargeOutcome.DECLINED,
    "created": ChargeOutcome.PENDING,
    "processing": ChargeOutcome.PENDING,
}

_REVERSE_STATUS_OUTCOMES: dict[str, ReverseOutcome] = {
    "approved": ReverseOutcome.DONE,
    "declined": ReverseOutcome.FAILED,
    "created": ReverseOutcome.PENDING,
    "processing": ReverseOutcome.PENDING,
}


def charge_outcome(order_status: str | None) -> ChargeOutcome:
    """Map Flitt's `order_status`. Anything not known, `reversed` included, needs review."""
    if order_status is None:
        return ChargeOutcome.NEEDS_REVIEW
    return _ORDER_STATUS_OUTCOMES.get(order_status, ChargeOutcome.NEEDS_REVIEW)


def reverse_outcome(reverse_status: str | None) -> ReverseOutcome:
    """Map Flitt's `reverse_status`. Anything not known is `unknown`."""
    if reverse_status is None:
        return ReverseOutcome.UNKNOWN
    return _REVERSE_STATUS_OUTCOMES.get(reverse_status, ReverseOutcome.UNKNOWN)


# ---------------------------------------------------------------------------
# Results
# ---------------------------------------------------------------------------


@dataclass(frozen=True, slots=True)
class SavedCard:
    """A saved card as a status answer (or the simulated save) gives it."""

    rectoken: str = field(repr=False)
    masked_card: str | None
    rectoken_lifetime: str | None


@dataclass(frozen=True, slots=True)
class SaveOrder:
    """A card-save order. Real: the browser goes to `checkout_url`. Simulated: `card` is set."""

    order_id: str
    checkout_url: str | None
    payment_id: str | None
    simulated: bool = False
    card: SavedCard | None = None


@dataclass(frozen=True, slots=True)
class OrderResult:
    """The answer of a charge (`/api/recurring`) or a status read (`/api/status/order_id`)."""

    order_id: str
    outcome: ChargeOutcome
    order_status: str | None
    amount: int | None = None
    currency: str | None = None
    payment_id: str | None = None
    rrn: str | None = None
    approval_code: str | None = None
    response_code: str | None = None
    actual_amount: int | None = None
    reversal_amount: int | None = None
    card: SavedCard | None = None
    mismatch: str | None = None  # why the answer did not match what was sent
    simulated: bool = False


ChargeResult = OrderResult
StatusResult = OrderResult


@dataclass(frozen=True, slots=True)
class ReverseResult:
    """The answer of a reversal (`/api/reverse/order_id`)."""

    order_id: str
    reverse_id: str
    outcome: ReverseOutcome
    reverse_status: str | None
    reversal_amount: int | None = None
    transaction_id: str | None = None
    response_code: str | None = None
    mismatch: str | None = None
    simulated: bool = False


# ---------------------------------------------------------------------------
# Parsing
# ---------------------------------------------------------------------------

# Measured on the test merchant on 6 December 2026
# (tests/fixtures/flitt/unknown-order.response.json):
# a status read of an order Flitt does not know answers failure with error_code 1018,
# "Order not found". The message pattern stays as a second signal.
ORDER_NOT_FOUND_CODE = "1018"
_ORDER_NOT_FOUND = re.compile(r"order\b.*\b(not found|does not exist|doesn't exist)", re.I)


def unwrap_answer(body: bytes) -> dict[str, object]:
    """The answer object, with or without the `{"response": {...}}` wrapper."""
    try:
        data = json.loads(body)
    except ValueError as exc:
        raise FlittBadAnswer("Flitt answer is not JSON") from exc
    if isinstance(data, dict) and isinstance(data.get("response"), dict):
        data = data["response"]
    if not isinstance(data, dict):
        raise FlittBadAnswer("Flitt answer is not a JSON object")
    return {str(k): v for k, v in data.items()}


def _text(answer: Mapping[str, object], name: str) -> str | None:
    value = answer.get(name)
    if value is None or value == "":
        return None
    return str(value)


def _int(answer: Mapping[str, object], name: str) -> int | None:
    value = answer.get(name)
    if isinstance(value, bool):
        return None
    if isinstance(value, int):
        return value
    if isinstance(value, str) and value.strip().lstrip("-").isdigit():
        return int(value)
    return None


def _redact(text: str, hidden: tuple[str, ...]) -> str:
    for value in hidden:
        if value:
            text = text.replace(value, "[redacted]")
    return text


def failure_of(answer: Mapping[str, object], hidden: tuple[str, ...] = ()) -> FlittError | None:
    """The error a failure answer stands for, or None for a success answer."""
    code = _text(answer, "error_code")
    status = _text(answer, "response_status")
    if code is None and status != "failure":
        return None
    message = _redact(_text(answer, "error_message") or "", hidden)
    if code is None:
        return FlittBadAnswer("Flitt answered failure without an error code")
    return FlittRejected(code, message)


def is_order_not_found(error: FlittRejected) -> bool:
    """True when a status failure says the order does not exist."""
    return str(error.code) == ORDER_NOT_FOUND_CODE or bool(_ORDER_NOT_FOUND.search(error.message))


def _check_signature(answer: Mapping[str, object], secret: str) -> None:
    if not verify_signature(answer, secret):
        raise FlittBadAnswer("Flitt answer signature is missing or wrong")


def parse_save_order(body: bytes, *, order_id: str) -> SaveOrder:
    """Answer of `POST /api/checkout/url`.

    Assumption: this answer is not signed (the research note shows only `checkout_url` and
    `payment_id`); a signature is checked by the caller's status read, never here.
    """
    answer = unwrap_answer(body)
    error = failure_of(answer)
    if error is not None:
        raise error
    checkout_url = _text(answer, "checkout_url")
    if checkout_url is None:
        raise FlittBadAnswer("Flitt save-order answer has no checkout_url")
    return SaveOrder(
        order_id=order_id, checkout_url=checkout_url, payment_id=_text(answer, "payment_id")
    )


def _order_result(
    answer: Mapping[str, object], *, order_id: str, expected_amount: int | None
) -> OrderResult:
    order_status = _text(answer, "order_status")
    outcome = charge_outcome(order_status)
    amount = _int(answer, "amount")
    mismatch: str | None = None
    if _text(answer, "order_id") != order_id:
        mismatch = "order_id"
    elif expected_amount is not None and amount != expected_amount:
        mismatch = "amount"
    if mismatch is not None:
        outcome = ChargeOutcome.NEEDS_REVIEW
    rectoken = _text(answer, "rectoken")
    card = (
        SavedCard(
            rectoken=rectoken,
            masked_card=_text(answer, "masked_card"),
            rectoken_lifetime=_text(answer, "rectoken_lifetime"),
        )
        if rectoken is not None
        else None
    )
    return OrderResult(
        order_id=order_id,
        outcome=outcome,
        order_status=order_status,
        amount=amount,
        currency=_text(answer, "currency"),
        payment_id=_text(answer, "payment_id"),
        rrn=_text(answer, "rrn"),
        approval_code=_text(answer, "approval_code"),
        response_code=_text(answer, "response_code"),
        actual_amount=_int(answer, "actual_amount"),
        reversal_amount=_int(answer, "reversal_amount"),
        card=card,
        mismatch=mismatch,
    )


def parse_charge(
    body: bytes, *, secret: str, order_id: str, amount: int, rectoken: str = ""
) -> OrderResult:
    """Answer of `POST /api/recurring`. A success answer must be signed."""
    answer = unwrap_answer(body)
    error = failure_of(answer, (rectoken,))
    if error is not None:
        raise error
    _check_signature(answer, secret)
    return _order_result(answer, order_id=order_id, expected_amount=amount)


def parse_status(
    body: bytes, *, secret: str, order_id: str, expected_amount: int | None = None
) -> OrderResult:
    """Answer of `POST /api/status/order_id`. A success answer must be signed.

    A failure that says the order does not exist gives outcome `NOT_FOUND`; whether that
    declines the payment depends on time since the charge (decision D3 row 47), the caller's
    rule.
    """
    answer = unwrap_answer(body)
    error = failure_of(answer)
    if isinstance(error, FlittRejected) and is_order_not_found(error):
        return OrderResult(
            order_id=order_id,
            outcome=ChargeOutcome.NOT_FOUND,
            order_status=None,
            response_code=error.code,
        )
    if error is not None:
        raise error
    _check_signature(answer, secret)
    return _order_result(answer, order_id=order_id, expected_amount=expected_amount)


def parse_reverse(body: bytes, *, secret: str, order_id: str, reverse_id: str) -> ReverseResult:
    """Answer of `POST /api/reverse/order_id`. A success answer must be signed.

    `reversal_amount` is not compared with the amount sent: the research note does not say
    whether it is this reversal or the sum of all reversals of the order.
    """
    answer = unwrap_answer(body)
    error = failure_of(answer)
    if error is not None:
        raise error
    _check_signature(answer, secret)
    reverse_status = _text(answer, "reverse_status")
    outcome = reverse_outcome(reverse_status)
    mismatch: str | None = None
    if _text(answer, "order_id") != order_id:
        mismatch = "order_id"
    elif (answered_id := _text(answer, "reverse_id")) is not None and answered_id != reverse_id:
        mismatch = "reverse_id"
    if mismatch is not None:
        outcome = ReverseOutcome.UNKNOWN
    return ReverseResult(
        order_id=order_id,
        reverse_id=reverse_id,
        outcome=outcome,
        reverse_status=reverse_status,
        reversal_amount=_int(answer, "reversal_amount"),
        transaction_id=_text(answer, "transaction_id"),
        response_code=_text(answer, "response_code"),
        mismatch=mismatch,
    )
