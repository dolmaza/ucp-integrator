"""Flitt's SHA-1 request and answer signature (spec part 03, section 10.1).

Recipe: the secret key, then every parameter value sorted by parameter name, joined by `|`,
hashed with SHA-1 and written as lowercase hex. Empty and absent values are left out together
with their separator; `0` is a real value and is kept. `signature` is never part of the string,
and for answers and callbacks `response_signature_string` is left out too.
"""

import hashlib
import hmac
import json
from collections.abc import Mapping

EXCLUDED_KEYS = frozenset({"signature", "response_signature_string"})


def _value_text(value: object) -> str | None:
    """The text a value contributes, or None when the value is left out as empty."""
    if value is None:
        return None
    if isinstance(value, bool):
        # Assumption, not documented by Flitt: booleans are signed as JSON writes them.
        return "true" if value else "false"
    if isinstance(value, str):
        return value or None
    if isinstance(value, int | float):
        return str(value)
    if isinstance(value, Mapping | list | tuple):
        if not value:
            return None
        # Assumption, not documented by Flitt: a nested object is signed as compact JSON.
        # T05 checks this against a saved real callback.
        return json.dumps(value, separators=(",", ":"), ensure_ascii=False)
    return str(value)


def signature_string(params: Mapping[str, object], secret: str) -> str:
    """The `|`-joined string that is hashed. It holds the secret: never log it."""
    parts = [secret]
    for name in sorted(params):
        if name in EXCLUDED_KEYS:
            continue
        text = _value_text(params[name])
        if text is not None:
            parts.append(text)
    return "|".join(parts)


def build_signature(params: Mapping[str, object], secret: str) -> str:
    """Flitt's signature of `params`: SHA-1, lowercase hex."""
    data = signature_string(params, secret).encode("utf-8")
    return hashlib.sha1(data).hexdigest()  # noqa: S324 - Flitt fixes SHA-1 for its signature


def verify_signature(params: Mapping[str, object], secret: str) -> bool:
    """True when `params["signature"]` is Flitt's signature of the other parameters."""
    given = params.get("signature")
    if not isinstance(given, str) or not given:
        return False
    expected = build_signature(params, secret)
    return hmac.compare_digest(expected.encode("ascii"), given.encode("utf-8"))
