"""The layer's two ES256 keys: consent (mandates, approvals) and receipt (receipts, refund records).

Both live in `DATA_DIR/keys/` as JWK files with mode 0600, created at first start.
"""

from dataclasses import dataclass
from pathlib import Path
from typing import Any

from ap2_mandates.keys import Jwk, kid_of, load_or_create, public_jwk

CONSENT_FILE = "consent.jwk.json"
RECEIPT_FILE = "receipt.jwk.json"


def key_paths(keys_dir: Path) -> dict[str, Path]:
    """The key files by role."""
    return {"consent": keys_dir / CONSENT_FILE, "receipt": keys_dir / RECEIPT_FILE}


@dataclass(frozen=True)
class ServiceKeys:
    """Private JWKs and their key ids. Never log or serialise `consent` or `receipt`."""

    consent: Jwk
    receipt: Jwk
    consent_kid: str
    receipt_kid: str

    def __repr__(self) -> str:  # keep private halves out of any repr
        return f"ServiceKeys(consent_kid={self.consent_kid!r}, receipt_kid={self.receipt_kid!r})"

    def jwks(self) -> dict[str, list[dict[str, Any]]]:
        """The public JWK Set served at `/.well-known/jwks.json` (RFC 7517)."""
        return {
            "keys": [
                {**public_jwk(self.consent, with_kid=True), "ap2_role": "consent"},
                {**public_jwk(self.receipt, with_kid=True), "ap2_role": "receipt"},
            ]
        }


def load_keys(keys_dir: Path) -> ServiceKeys:
    """Load both keys, creating any that is missing."""
    paths = key_paths(keys_dir)
    consent = load_or_create(paths["consent"])
    receipt = load_or_create(paths["receipt"])
    return ServiceKeys(consent, receipt, kid_of(consent), kid_of(receipt))
