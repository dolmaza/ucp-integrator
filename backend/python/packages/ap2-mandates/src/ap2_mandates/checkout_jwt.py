"""The gateway-signed checkout JWT and its `merchant_authorization` (part 04, 4.1).

The gateway signs a checkout with a detached JWS `header..signature` over the JCS
(RFC 8785) form of the checkout without its `ap2` member, header
`{"alg":"ES256","kid":<kid>}` [M MerchantAuthorization.cs:20-31]. Attached, the same JWS
is the checkout JWT a closed checkout mandate carries.

Bodies are filled by task T09; signatures are frozen by T06.
"""

from collections.abc import Mapping, Sequence
from typing import Any

from ap2_mandates import hashing


def canonical_payload(checkout: Mapping[str, Any]) -> bytes:
    """Return the JCS bytes of `checkout` without its top-level `ap2` member: the signed
    payload. It must equal the .NET gateway's bytes for the T07a fixture [R9]."""
    raise NotImplementedError("T09")


def sign_merchant_authorization(
    checkout: Mapping[str, Any], gateway_key: Mapping[str, object]
) -> str:
    """Return the detached JWS `header..signature` over `canonical_payload(checkout)`,
    header `{"alg":"ES256","kid":<RFC 7638 thumbprint>}` [D4 row 22]. Used by the
    mock client's stand-in gateway and by tests. Raises ValueError for a public key."""
    raise NotImplementedError("T09")


def attach(checkout: Mapping[str, Any], merchant_authorization: str) -> str:
    """Return the attached checkout JWT `header.<b64url(canonical_payload)>.signature`
    (agent side; named `ap2_mandates.checkout_jwt.attach` in the agent's contract).

    `merchant_authorization` is the detached JWS from `checkout["ap2"]`; the caller
    passes it, as `MerchantAuthorization.Attach(detached, checkout)` does. Raises
    ValueError when it is not of the form `header..signature`. Does not verify.
    """
    raise NotImplementedError("T09")


def verify_checkout_jwt(checkout_jwt: str, keys: Sequence[Mapping[str, object]]) -> dict[str, Any]:
    """Verify a checkout JWT under a gateway's JWK set (its UCP profile `keys[]`) and
    return the checkout (the payload, a JSON object).

    The JWS must have `alg` ES256 and no header `jwk`. The key is chosen by header `kid`:
    a JWK matches when its `kid` member equals it, or, lacking `kid`, when its RFC 7638
    thumbprint does; a header without `kid` is tried against every P-256 key.
    Raises `Ap2Error(merchant_authorization_invalid, rule)`: `checkout.kid` when no key
    of the set matches the `kid` (the registry then refreshes the set once and calls
    again [part 02, row 9]); `checkout.signature` when the signature fails;
    `token.format`, `token.alg`, `token.header` for the shape.
    """
    raise NotImplementedError("T09")


def checkout_hash(checkout_jwt: str) -> str:
    """Return the checkout hash = `transaction_id` = `checkout_hash` claim: `sd_hash` of
    the checkout JWT string [part 04, 2.7]."""
    return hashing.sd_hash(checkout_jwt)
