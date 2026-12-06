"""The service's frozen error-code table (part 03, section 1.2; D3 rows 1 to 9).

Every code that any JSON door may answer, the package's own codes included, with its
default HTTP status, the one `fix` sentence, `retryable`, `side_effects` and, where the
spec gives one, `retry_after_seconds`. Defaults (D3 rows 4, 5): `retryable` is true only
for `busy`, `psp_unavailable`, `refund_in_progress`, `gateway_unreachable` and
`charge_in_progress`; `side_effects` is `unknown` where a Flitt call may have happened,
and always for `charge_in_progress`. A new code is added by the orchestrating session
only, together with `CONTRACTS.md`.
"""

from dataclasses import dataclass
from typing import Final, Literal

from ap2_mandates import errors as pkg

type SideEffects = Literal["none", "complete", "unknown"]

# Package codes, re-exported so the service names every code from one module.
MANDATE_INVALID_SIGNATURE: Final = pkg.MANDATE_INVALID_SIGNATURE
MANDATE_EXPIRED: Final = pkg.MANDATE_EXPIRED
MANDATE_SCOPE_MISMATCH: Final = pkg.MANDATE_SCOPE_MISMATCH
AGENT_MISSING_KEY: Final = pkg.AGENT_MISSING_KEY
MERCHANT_AUTHORIZATION_INVALID: Final = pkg.MERCHANT_AUTHORIZATION_INVALID
DIGEST_MISMATCH: Final = pkg.DIGEST_MISMATCH
SIGNATURE_MISSING: Final = pkg.SIGNATURE_MISSING
SIGNATURE_INVALID: Final = pkg.SIGNATURE_INVALID
KEY_NOT_FOUND: Final = pkg.KEY_NOT_FOUND

# The service's own codes.
REQUEST_INVALID: Final = "request_invalid"
IDEMPOTENCY_KEY_MISSING: Final = "idempotency_key_missing"
IDEMPOTENCY_KEY_REUSED: Final = "idempotency_key_reused"
LIMITS_INVALID: Final = "limits_invalid"
NOT_FOUND: Final = "not_found"
METHOD_NOT_ALLOWED: Final = "method_not_allowed"
TRANSACTION_REPLAYED: Final = "transaction_replayed"
CARD_NOT_SAVED: Final = "card_not_saved"
GATEWAY_UNREACHABLE: Final = "gateway_unreachable"
TOKEN_NOT_RELEASABLE: Final = "token_not_releasable"
BUSY: Final = "busy"
SHOP_KEY_INVALID: Final = "shop_key_invalid"
TOKEN_UNKNOWN: Final = "token_unknown"
TOKEN_EXPIRED: Final = "token_expired"
TOKEN_RELEASED: Final = "token_released"
CHECKOUT_MISMATCH: Final = "checkout_mismatch"
AMOUNT_MISMATCH: Final = "amount_mismatch"
CHARGE_IN_PROGRESS: Final = "charge_in_progress"
TOKEN_WRONG_SHOP: Final = "token_wrong_shop"
CHARGE_DECLINED: Final = "charge_declined"
PSP_ERROR: Final = "psp_error"
PSP_UNAVAILABLE: Final = "psp_unavailable"
NOT_REFUNDABLE: Final = "not_refundable"
REFUND_IN_PROGRESS: Final = "refund_in_progress"
REFUND_FAILED: Final = "refund_failed"
INTERNAL_ERROR: Final = "internal_error"

# Rules the service sets itself (D3 row 1).
RULE_BODY_SIZE: Final = "body.size"

NEW_KEY = "send it again with a new Idempotency-Key"


@dataclass(frozen=True)
class CodeInfo:
    status: int
    fix: str
    retryable: bool = False
    side_effects: SideEffects = "none"
    retry_after_seconds: int | None = None


CODES: Final[dict[str, CodeInfo]] = {
    DIGEST_MISMATCH: CodeInfo(
        400, "Compute Content-Digest over the exact body bytes you send, sign again and resend"
    ),
    SIGNATURE_MISSING: CodeInfo(
        401, "Sign the request with RFC 9421 using your agent key and send it again"
    ),
    SIGNATURE_INVALID: CodeInfo(
        401,
        "Sign again with a fresh created time, covering every required component, "
        "with a single Signature label",
    ),
    KEY_NOT_FOUND: CodeInfo(
        401, "No limits are on record for this agent key; propose limits again"
    ),
    REQUEST_INVALID: CodeInfo(422, "Correct the field named in rule and " + NEW_KEY),
    IDEMPOTENCY_KEY_MISSING: CodeInfo(
        422, "Add an Idempotency-Key header holding a new UUID and send the request again"
    ),
    IDEMPOTENCY_KEY_REUSED: CodeInfo(422, "This key was used for a different request; " + NEW_KEY),
    LIMITS_INVALID: CodeInfo(
        400, "Correct the limit named in rule and propose again with a new Idempotency-Key"
    ),
    NOT_FOUND: CodeInfo(404, "Check the path and the id; only your own records can be read"),
    METHOD_NOT_ALLOWED: CodeInfo(405, "Use the method CONTRACTS.md gives for this path"),
    MANDATE_INVALID_SIGNATURE: CodeInfo(
        403, "Close the mandate again with the agent key the limits name and " + NEW_KEY
    ),
    AGENT_MISSING_KEY: CodeInfo(
        403, "Use the open mandates this layer issued for your limits; propose limits again"
    ),
    MANDATE_EXPIRED: CodeInfo(
        403, "Close the mandate again and send a new request with a new Idempotency-Key"
    ),
    MANDATE_SCOPE_MISMATCH: CodeInfo(
        403,
        "The purchase is outside your limits (see rule); change the purchase or propose "
        "new limits, then " + NEW_KEY,
    ),
    MERCHANT_AUTHORIZATION_INVALID: CodeInfo(
        403, "Fetch the checkout from the shop again, unchanged, and " + NEW_KEY
    ),
    TRANSACTION_REPLAYED: CodeInfo(
        403,
        "This checkout already has a live payment request; read it with "
        "GET /agent/v1/payment-requests/{live_payment_request_id}",
    ),
    CARD_NOT_SAVED: CodeInfo(
        409, "A person must save a card at <PUBLIC_BASE_URL>/card; then send the request again"
    ),
    GATEWAY_UNREACHABLE: CodeInfo(
        503,
        "The shop's gateway profile could not be fetched; nothing was changed; send the "
        "same request again later",
        retryable=True,
    ),
    TOKEN_NOT_RELEASABLE: CodeInfo(
        409, "The token was already redeemed or has expired; nothing is left to release"
    ),
    BUSY: CodeInfo(
        503,
        "Nothing was changed; send the same request again after retry_after_seconds",
        retryable=True,
        retry_after_seconds=1,
    ),
    SHOP_KEY_INVALID: CodeInfo(
        401, "Send Authorization: Bearer with the shop key registered for your shop"
    ),
    TOKEN_UNKNOWN: CodeInfo(
        404, "Ask the agent for the token again; this one is not known to the layer"
    ),
    TOKEN_EXPIRED: CodeInfo(
        410, "The token lived 10 minutes; the agent must request a new payment"
    ),
    TOKEN_RELEASED: CodeInfo(
        409, "The agent released this token; the agent must request a new payment"
    ),
    CHECKOUT_MISMATCH: CodeInfo(
        409, "Send the checkout_hash of the checkout the token was issued for"
    ),
    AMOUNT_MISMATCH: CodeInfo(
        409, "Send the amount and currency the token was issued for, in minor units"
    ),
    CHARGE_IN_PROGRESS: CodeInfo(
        409,
        "The first charge with this token is still running; read GET /shop/v1/payments/"
        "{payment_id} or send the same charge again after retry_after_seconds; keep the "
        "order on hold, never mark it failed",
        retryable=True,
        side_effects="unknown",
        retry_after_seconds=2,
    ),
    TOKEN_WRONG_SHOP: CodeInfo(
        403, "This token was issued for another shop; it cannot be charged here"
    ),
    CHARGE_DECLINED: CodeInfo(
        402, "The payment was declined (see decline_reason); the agent must request a new payment"
    ),
    PSP_ERROR: CodeInfo(
        502, "Flitt refused the request (see psp_code); nothing was charged; tell the operator"
    ),
    PSP_UNAVAILABLE: CodeInfo(
        502,
        "Flitt could not be reached and nothing was charged; the agent must request a new payment",
        retryable=True,
    ),
    NOT_REFUNDABLE: CodeInfo(
        409, "Read GET /shop/v1/payments/{payment_id}; refund at most the amount not refunded"
    ),
    REFUND_IN_PROGRESS: CodeInfo(
        409,
        "Another refund of this payment is not final; read GET /shop/v1/payments/"
        "{payment_id} and try again after retry_after_seconds",
        retryable=True,
        retry_after_seconds=2,
    ),
    REFUND_FAILED: CodeInfo(
        502, "Flitt reported that the reversal failed; nothing was refunded; tell the operator"
    ),
    INTERNAL_ERROR: CodeInfo(
        500,
        "Read the record's status (GET on the payment request or payment) before any retry, "
        "and report the request_id",
        side_effects="unknown",
    ),
}


def info(code: str) -> CodeInfo:
    """The table entry for a code; an unlisted code (to be added to the list) gets a
    plain 400 entry so the answer still has the one body shape."""
    return CODES.get(code) or CodeInfo(400, "")


def doc_anchor(code: str) -> str:
    return f"CONTRACTS.md#err-{code}"
