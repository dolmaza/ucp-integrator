"""Payment receipts, error receipts and refund records (part 04, 4.2; part 03, section 8).

All are compact JWS signed with the receipt key (not the consent key), header
`{"alg":"ES256","kid":<receipt kid>,"typ":"JWT"}`. Claims are dumped without the
members that are None.

Bodies are filled by task T09; signatures are frozen by T06.
"""

from collections.abc import Mapping, Sequence
from typing import Final, Literal

from pydantic import BaseModel, ConfigDict

from ap2_mandates import errors, hashing, sdjwt
from ap2_mandates import keys as jwk_tools

_TYP: Final = "JWT"

STATUS_SUCCESS: Final = "Success"
STATUS_ERROR: Final = "Error"
STATUS_PENDING: Final = "Pending"


class _Claims(BaseModel):
    model_config = ConfigDict(strict=True, frozen=True, extra="forbid")


class PaymentReceipt(_Claims):
    """A payment receipt. AP2 claims: `status`, `iss` (`AP2_ISSUER`), `iat`, `reference`,
    `payment_id`, `psp_confirmation_id` (Flitt `payment_id`), `network_confirmation_id`
    (Flitt `rrn`), `error`, `error_description`. Our extensions: `jti` (= payment id),
    `transaction_id`, `amount` (minor units), `currency`, `payee_id`, `simulated`.
    The Flitt ids are None for a simulated charge."""

    status: Literal["Success", "Error"]
    iss: str
    iat: int
    reference: str
    payment_id: str
    psp_confirmation_id: str | None = None
    network_confirmation_id: str | None = None
    error: str | None = None
    error_description: str | None = None
    jti: str
    transaction_id: str
    amount: int
    currency: str
    payee_id: str
    simulated: bool


class ErrorReceipt(_Claims):
    """An error receipt on a deny of `POST /payment-requests` (rows 3 to 18 except 17).
    The receipt's own `iss` and `iat` plus the claims N14(3) names, and no extension
    claims [D3 row 29]: `status: Error`, `error` (the error code),
    `error_description`, `reference` (None when no token could be parsed [N15(d)]), and
    `payment_id` = the payment request id."""

    status: Literal["Error"] = STATUS_ERROR
    iss: str
    iat: int
    error: str
    error_description: str
    reference: str | None = None
    payment_id: str


class RefundRecord(_Claims):
    """A refund record (our extension): `iss`, `iat`, `jti` (refund id), `type: refund`,
    `payment_id`, `reference` (the payment receipt's), `amount`, `currency`, `status`,
    `simulated`."""

    iss: str
    iat: int
    jti: str
    type: Literal["refund"] = "refund"
    payment_id: str
    reference: str
    amount: int
    currency: str
    status: Literal["Success", "Error", "Pending"]
    simulated: bool


type Receipt = PaymentReceipt | ErrorReceipt | RefundRecord


def sign_receipt(claims: Receipt, *, receipt_key: Mapping[str, object]) -> str:
    """Sign the claims with the private receipt key and return the compact JWS. Raises
    ValueError for a public key."""
    header = {"kid": jwk_tools.kid_of(receipt_key), "typ": _TYP}
    return sdjwt.sign_jws(header, claims.model_dump(exclude_none=True), receipt_key)


def verify_receipt(token: str, keys: Sequence[Mapping[str, object]]) -> Receipt:
    """Verify a receipt or record under a JWK set (the layer's `/.well-known/jwks.json`
    `keys`), choosing the key by header `kid`, and return its claims: a `RefundRecord`
    when `type` is `refund`, else a `PaymentReceipt` when `jti` is present, else an
    `ErrorReceipt`. Raises ValueError when the shape, the `kid`, the `alg` (ES256 only)
    or the signature is wrong."""
    try:
        jws = sdjwt.parse_jws(token)
    except errors.Ap2Error as exc:
        raise ValueError(f"a receipt is not a valid JWS ({exc.rule})") from None
    kid = jws.header.get("kid")
    if not isinstance(kid, str) or jws.header.get("typ") != _TYP:
        raise ValueError("a receipt header needs a kid and typ JWT")
    candidates = [jwk for jwk in keys if _key_id(jwk) == kid]
    if not candidates:
        raise ValueError("no key of the set matches the receipt kid")
    if not any(sdjwt.signature_valid(token, jwk) for jwk in candidates):
        raise ValueError("the receipt signature does not verify")
    claims = jws.payload
    if claims.get("type") == "refund":
        return RefundRecord.model_validate(claims)
    if "jti" in claims:
        return PaymentReceipt.model_validate(claims)
    return ErrorReceipt.model_validate(claims)


def _key_id(jwk: Mapping[str, object]) -> str | None:
    """The key's `kid` member, else its thumbprint; None for a key that is not P-256."""
    try:
        thumbprint = jwk_tools.kid_of(jwk)
    except ValueError:
        return None
    kid = jwk.get("kid")
    return kid if isinstance(kid, str) else thumbprint


def reference_of(final_presentation: str) -> str:
    """Return the receipt `reference`: hash of the final token of the payment chain as
    presented, `jwt~disclosures~` [N14(2)]."""
    return hashing.sd_hash(final_presentation)


def chain_reference(chain: str) -> str | None:
    """Return `reference_of` the last token of a chain that may have failed verification
    (for an error receipt), or None when the chain does not split into tokens that each
    parse as an SD-JWT presentation [N15(d)]."""
    try:
        tokens = sdjwt.split_chain(chain)
        for token in tokens:
            sdjwt.parse(token)
        return reference_of(tokens[-1])
    except errors.Ap2Error, ValueError:
        return None
