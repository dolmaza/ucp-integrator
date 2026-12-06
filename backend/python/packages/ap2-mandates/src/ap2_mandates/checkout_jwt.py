"""The gateway-signed checkout JWT and its `merchant_authorization` (part 04, 4.1).

The gateway signs a checkout with a detached JWS `header..signature` over the JCS
(RFC 8785) form of the checkout without its `ap2` member, header
`{"alg":"ES256","kid":<kid>}` [M MerchantAuthorization.cs:20-31]. Attached, the same JWS
is the checkout JWT a closed checkout mandate carries.

Bodies are filled by task T09; signatures are frozen by T06.
"""

from collections.abc import Mapping, Sequence
from typing import Any, Final, NoReturn

import jcs
from joserfc import jws as jose_jws

from ap2_mandates import b64, errors, hashing, sdjwt
from ap2_mandates import keys as jwk_tools

_AP2: Final = "ap2"
_EXACT_INT_LIMIT: Final = 2**53


def _as_doubles(value: Any) -> Any:
    """Turn every integer beyond 2^53 into its IEEE double, as RFC 8785 section 3.2.2.3
    reads every JSON number (the gateway's .NET `Jcs` does the same: `9007199254740993`
    gives `9007199254740992`). The `jcs` library refuses such an integer instead."""
    if isinstance(value, bool):
        return value
    if isinstance(value, int) and abs(value) > _EXACT_INT_LIMIT:
        return float(value)
    if isinstance(value, Mapping):
        return {name: _as_doubles(member) for name, member in value.items()}
    if isinstance(value, list | tuple):
        return [_as_doubles(item) for item in value]
    return value


def _fail(rule: str, message: str) -> NoReturn:
    raise errors.Ap2Error(errors.MERCHANT_AUTHORIZATION_INVALID, rule, message)


def _detached_parts(merchant_authorization: str) -> tuple[str, str]:
    parts = merchant_authorization.split(".")
    if len(parts) != 3 or not parts[0] or parts[1] or not parts[2]:
        raise ValueError("merchant_authorization is not a detached JWS header..signature")
    return parts[0], parts[2]


def _key_matches(jwk: Mapping[str, object], kid: str | None) -> bool:
    try:
        thumbprint = jwk_tools.kid_of(jwk)
    except ValueError:
        return False
    if kid is None:
        return True
    own_kid = jwk.get("kid")
    return own_kid == kid if own_kid is not None else thumbprint == kid


def canonical_payload(checkout: Mapping[str, Any]) -> bytes:
    """Return the JCS bytes of `checkout` without its top-level `ap2` member: the signed
    payload. It must equal the .NET gateway's bytes for the T07a fixture [R9]."""
    members = {name: value for name, value in checkout.items() if name != _AP2}
    return jcs.canonicalize(_as_doubles(members))


def sign_merchant_authorization(
    checkout: Mapping[str, Any], gateway_key: Mapping[str, object]
) -> str:
    """Return the detached JWS `header..signature` over `canonical_payload(checkout)`,
    header `{"alg":"ES256","kid":<RFC 7638 thumbprint>}` [D4 row 22]. Used by the
    mock client's stand-in gateway and by tests. Raises ValueError for a public key."""
    if not jwk_tools.is_private(gateway_key):
        raise ValueError("signing needs a private key")
    header = {"alg": sdjwt.ALG, "kid": jwk_tools.kid_of(gateway_key)}
    compact = jose_jws.serialize_compact(
        header, canonical_payload(checkout), jwk_tools.to_key(gateway_key), algorithms=[sdjwt.ALG]
    )
    protected, _, signature = compact.split(".")
    return f"{protected}..{signature}"


def attach(checkout: Mapping[str, Any], merchant_authorization: str) -> str:
    """Return the attached checkout JWT `header.<b64url(canonical_payload)>.signature`
    (agent side; named `ap2_mandates.checkout_jwt.attach` in the agent's contract).

    `merchant_authorization` is the detached JWS from `checkout["ap2"]`; the caller
    passes it, as `MerchantAuthorization.Attach(detached, checkout)` does. Raises
    ValueError when it is not of the form `header..signature`. Does not verify.
    """
    protected, signature = _detached_parts(merchant_authorization)
    return f"{protected}.{b64.encode(canonical_payload(checkout))}.{signature}"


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
    jws = sdjwt.parse_jws(checkout_jwt, code=errors.MERCHANT_AUTHORIZATION_INVALID)
    kid = jws.header.get("kid")
    if kid is not None and not isinstance(kid, str):
        _fail(errors.RULE_TOKEN_HEADER, "the checkout JWT header kid is not a string")
    candidates = [jwk for jwk in keys if _key_matches(jwk, kid)]
    if not candidates:
        _fail(errors.RULE_CHECKOUT_KID, "no key of the gateway's key set matches the checkout kid")
    if not any(sdjwt.signature_valid(checkout_jwt, jwk) for jwk in candidates):
        _fail(errors.RULE_CHECKOUT_SIGNATURE, "the checkout JWT signature does not verify")
    return jws.payload


def checkout_hash(checkout_jwt: str) -> str:
    """Return the checkout hash = `transaction_id` = `checkout_hash` claim: `sd_hash` of
    the checkout JWT string [part 04, 2.7]."""
    return hashing.sd_hash(checkout_jwt)
