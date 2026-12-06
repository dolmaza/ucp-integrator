"""ES256 (P-256) keys as JWK dictionaries."""

import json
import os
from collections.abc import Mapping
from pathlib import Path

from joserfc.jwk import ECKey

from ap2_mandates.hashing import thumbprint

type Jwk = dict[str, str]

_PUBLIC_MEMBERS = ("kty", "crv", "x", "y")


def generate_es256() -> Jwk:
    """Return a new private P-256 JWK: `kty`, `crv`, `x`, `y`, `d`."""
    key = ECKey.generate_key("P-256")
    return {name: str(value) for name, value in key.as_dict(private=True).items()}


def public_jwk(jwk: Mapping[str, object], *, with_kid: bool = False) -> Jwk:
    """Rebuild the public JWK from `kty`, `crv`, `x` and `y` only; never copies `d`.

    With `with_kid` the result also carries `kid` (the thumbprint), `use` and `alg`,
    which is the form served in a JWK set.
    """
    kid = thumbprint(jwk)
    public = {name: str(jwk[name]) for name in _PUBLIC_MEMBERS}
    if with_kid:
        public |= {"kid": kid, "use": "sig", "alg": "ES256"}
    return public


def is_private(jwk: Mapping[str, object]) -> bool:
    """Say whether the JWK carries a private member."""
    return "d" in jwk


def kid_of(jwk: Mapping[str, object]) -> str:
    """Return the key id: the RFC 7638 thumbprint."""
    return thumbprint(jwk)


def to_key(jwk: Mapping[str, object]) -> ECKey:
    """Return the joserfc key for signing (private JWK) or verifying (public JWK)."""
    thumbprint(jwk)
    members: dict[str, str | list[str]] = {
        name: str(jwk[name]) for name in (*_PUBLIC_MEMBERS, "d") if name in jwk
    }
    return ECKey.import_key(members)


def save_jwk(path: Path, jwk: Mapping[str, object]) -> None:
    """Write a JWK as JSON with owner-only permissions, creating parent folders."""
    path.parent.mkdir(parents=True, exist_ok=True)
    descriptor = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_TRUNC, 0o600)
    with os.fdopen(descriptor, "w", encoding="utf-8") as handle:
        json.dump(dict(jwk), handle)
    os.chmod(path, 0o600)


def load_jwk(path: Path) -> Jwk:
    """Read a JWK written by `save_jwk`; raise ValueError if it is not a P-256 JWK."""
    data = json.loads(path.read_text(encoding="utf-8"))
    if not isinstance(data, dict):
        raise ValueError("key file does not hold a JWK object")
    thumbprint(data)
    return {str(name): str(value) for name, value in data.items()}


def load_or_create(path: Path) -> Jwk:
    """Load the private JWK at `path`, creating and saving a new one if it is missing."""
    if path.exists():
        return load_jwk(path)
    jwk = generate_es256()
    save_jwk(path, jwk)
    return jwk
