"""The one hash used for digests, and the RFC 7638 key thumbprint."""

import hashlib
import json
from collections.abc import Mapping

from ap2_mandates import b64

SD_ALG = "sha-256"


def sha256_b64url(data: bytes) -> str:
    """Return base64url without padding of SHA-256 over the bytes."""
    return b64.encode(hashlib.sha256(data).digest())


def sd_hash(text: str, alg: str = SD_ALG) -> str:
    """Hash the ASCII bytes of a string: disclosure digests, `sd_hash`, `checkout_hash`.

    Raises ValueError for another algorithm and UnicodeEncodeError for non-ASCII text.
    """
    if alg != SD_ALG:
        raise ValueError(f"unsupported hash algorithm: {alg}")
    return sha256_b64url(text.encode("ascii"))


def thumbprint(jwk: Mapping[str, object]) -> str:
    """Return the RFC 7638 SHA-256 thumbprint of a P-256 JWK; it is the key's `kid`."""
    if jwk.get("kty") != "EC" or jwk.get("crv") != "P-256":
        raise ValueError("only EC P-256 keys are supported")
    members = {name: jwk[name] for name in ("crv", "kty", "x", "y")}
    if not all(isinstance(value, str) and value for value in members.values()):
        raise ValueError("JWK lacks crv, kty, x or y")
    canonical = json.dumps(members, separators=(",", ":"), sort_keys=True)
    return sha256_b64url(canonical.encode("ascii"))
