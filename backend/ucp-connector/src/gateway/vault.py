"""Users, delivery addresses, cards and connector tokens.

Personal fields are encrypted at rest with AES-GCM. Only the checkout assembler and the platform UI read them;
MCP tools get labels only.
"""

import base64
import hashlib
import hmac
import json
import os
import secrets
import sqlite3
import uuid
from datetime import UTC, datetime

from cryptography.hazmat.primitives.ciphers.aead import AESGCM


ADDRESS_FIELDS = ("first_name", "last_name", "phone_number", "street_address", "address_locality", "address_country", "postal_code")
SCRYPT = {"n": 2**14, "r": 8, "p": 1}


class VaultError(Exception):
    pass


def _now() -> str:
    return datetime.now(UTC).isoformat()


class Vault:
    def __init__(self, db: sqlite3.Connection, encryption_key: str):
        key = base64.urlsafe_b64decode(encryption_key + "=" * (-len(encryption_key) % 4))
        if len(key) != 32:
            raise ValueError("GATEWAY_ENCRYPTION_KEY must be 32 bytes, base64url")
        self._db = db
        self._aead = AESGCM(key)
        self._lookup_key = hmac.new(key, b"lookup", hashlib.sha256).digest()

    # Encryption ---------------------------------------------------------------------------------------------------

    def _seal(self, purpose: str, value: str) -> bytes:
        nonce = os.urandom(12)
        return nonce + self._aead.encrypt(nonce, value.encode(), purpose.encode())

    def _open(self, purpose: str, sealed: bytes) -> str:
        return self._aead.decrypt(sealed[:12], sealed[12:], purpose.encode()).decode()

    def _email_lookup(self, email: str) -> str:
        return hmac.new(self._lookup_key, email.strip().lower().encode(), hashlib.sha256).hexdigest()

    # Users ----------------------------------------------------------------------------------------------------------

    def create_user(self, email: str, password: str) -> str:
        if "@" not in email or len(password) < 8:
            raise VaultError("invalid_registration")
        user_id = f"usr_{uuid.uuid4().hex}"
        try:
            self._db.execute(
                "INSERT INTO users (id, email_lookup, email_enc, password_hash, created_at) VALUES (?, ?, ?, ?, ?)",
                (user_id, self._email_lookup(email), self._seal(f"email:{user_id}", email.strip()), _hash_password(password), _now()),
            )
        except sqlite3.IntegrityError as error:
            raise VaultError("email_taken") from error
        return user_id

    def authenticate(self, email: str, password: str) -> str | None:
        row = self._db.execute("SELECT id, password_hash FROM users WHERE email_lookup = ?", (self._email_lookup(email),)).fetchone()
        if row is None:
            _hash_password(password)  # same work either way
            return None
        return row["id"] if _check_password(password, row["password_hash"]) else None

    def email(self, user_id: str) -> str:
        row = self._db.execute("SELECT email_enc FROM users WHERE id = ?", (user_id,)).fetchone()
        return self._open(f"email:{user_id}", row["email_enc"])

    # Connector tokens -----------------------------------------------------------------------------------------------

    def issue_connector_token(self, user_id: str) -> str:
        """Replaces any earlier token. The token is returned once and stored only as a hash."""
        token = secrets.token_urlsafe(32)
        self._db.execute("DELETE FROM connector_tokens WHERE user_id = ?", (user_id,))
        self._db.execute(
            "INSERT INTO connector_tokens (token_hash, user_id, created_at) VALUES (?, ?, ?)",
            (hashlib.sha256(token.encode()).hexdigest(), user_id, _now()),
        )
        return token

    def revoke_connector_token(self, user_id: str) -> None:
        self._db.execute("DELETE FROM connector_tokens WHERE user_id = ?", (user_id,))

    def has_connector_token(self, user_id: str) -> bool:
        return self._db.execute("SELECT 1 FROM connector_tokens WHERE user_id = ?", (user_id,)).fetchone() is not None

    def user_for_token(self, token: str) -> str | None:
        row = self._db.execute(
            "SELECT user_id FROM connector_tokens WHERE token_hash = ?", (hashlib.sha256(token.encode()).hexdigest(),)
        ).fetchone()
        return row["user_id"] if row else None

    # Addresses ------------------------------------------------------------------------------------------------------

    def add_address(self, user_id: str, label: str, details: dict[str, str], default: bool = False) -> None:
        label = _label(label)
        clean = {k: str(details.get(k, "")).strip() for k in ADDRESS_FIELDS}
        if not clean["street_address"] or not clean["address_locality"]:
            raise VaultError("address_incomplete")
        address_id = f"adr_{uuid.uuid4().hex}"
        try:
            self._db.execute(
                "INSERT INTO addresses (id, user_id, label, details_enc) VALUES (?, ?, ?, ?)",
                (address_id, user_id, label, self._seal(f"address:{user_id}", json.dumps(clean, ensure_ascii=False))),
            )
        except sqlite3.IntegrityError as error:
            raise VaultError("label_taken") from error
        if default or not self._db.execute("SELECT 1 FROM addresses WHERE user_id = ? AND is_default = 1", (user_id,)).fetchone():
            self.set_default_address(user_id, label)

    def update_address(
        self, user_id: str, old_label: str, new_label: str, details: dict[str, str], default: bool = False
    ) -> None:
        new_label = _label(new_label)
        clean = {k: str(details.get(k, "")).strip() for k in ADDRESS_FIELDS}
        if not clean["street_address"] or not clean["address_locality"]:
            raise VaultError("address_incomplete")
        row = self._db.execute("SELECT id FROM addresses WHERE user_id = ? AND label = ?", (user_id, old_label)).fetchone()
        if row is None:
            raise VaultError("address_not_found")
        try:
            self._db.execute(
                "UPDATE addresses SET label = ?, details_enc = ? WHERE id = ?",
                (new_label, self._seal(f"address:{user_id}", json.dumps(clean, ensure_ascii=False)), row["id"]),
            )
        except sqlite3.IntegrityError as error:
            raise VaultError("label_taken") from error
        if default:
            self.set_default_address(user_id, new_label)

    def delete_address(self, user_id: str, label: str) -> None:
        self._db.execute("DELETE FROM addresses WHERE user_id = ? AND label = ?", (user_id, label))
        if not self._db.execute("SELECT 1 FROM addresses WHERE user_id = ? AND is_default = 1", (user_id,)).fetchone():
            first = self._db.execute("SELECT label FROM addresses WHERE user_id = ? ORDER BY label LIMIT 1", (user_id,)).fetchone()
            if first:
                self.set_default_address(user_id, first["label"])

    def set_default_address(self, user_id: str, label: str) -> None:
        self._db.execute("UPDATE addresses SET is_default = (label = ?) WHERE user_id = ?", (label, user_id))

    def addresses(self, user_id: str) -> list[dict]:
        rows = self._db.execute("SELECT label, is_default, details_enc FROM addresses WHERE user_id = ? ORDER BY label", (user_id,))
        return [{"label": r["label"], "default": bool(r["is_default"]), **json.loads(self._open(f"address:{user_id}", r["details_enc"]))} for r in rows]

    def address_labels(self, user_id: str) -> list[dict]:
        rows = self._db.execute("SELECT label, is_default FROM addresses WHERE user_id = ? ORDER BY label", (user_id,))
        return [{"label": r["label"], "default": bool(r["is_default"])} for r in rows]

    def address(self, user_id: str, label: str | None) -> tuple[str, dict[str, str]] | None:
        """The address with this label, or the default one when label is None."""
        for entry in self.addresses(user_id):
            if (label is None and entry["default"]) or entry["label"] == label:
                return entry["label"], {k: entry[k] for k in ADDRESS_FIELDS}
        return None

    # Cards ----------------------------------------------------------------------------------------------------------

    def add_card(self, user_id: str, label: str, brand: str, last4: str, token: str, default: bool = False) -> None:
        label = _label(label)
        try:
            self._db.execute(
                "INSERT INTO cards (id, user_id, label, brand, last4, token_enc) VALUES (?, ?, ?, ?, ?, ?)",
                (f"crd_{uuid.uuid4().hex}", user_id, label, brand, last4, self._seal(f"card:{user_id}", token)),
            )
        except sqlite3.IntegrityError as error:
            raise VaultError("label_taken") from error
        if default or not self._db.execute("SELECT 1 FROM cards WHERE user_id = ? AND is_default = 1", (user_id,)).fetchone():
            self.set_default_card(user_id, label)

    def delete_card(self, user_id: str, label: str) -> None:
        self._db.execute("DELETE FROM cards WHERE user_id = ? AND label = ?", (user_id, label))

    def set_default_card(self, user_id: str, label: str) -> None:
        self._db.execute("UPDATE cards SET is_default = (label = ?) WHERE user_id = ?", (label, user_id))

    def cards(self, user_id: str) -> list[dict]:
        rows = self._db.execute("SELECT label, brand, last4, is_default FROM cards WHERE user_id = ? ORDER BY label", (user_id,))
        return [{"label": r["label"], "brand": r["brand"], "last4": r["last4"], "default": bool(r["is_default"])} for r in rows]

    def card_token(self, user_id: str, label: str | None) -> tuple[str, str] | None:
        """(label, token) for this label, or for the default card when label is None."""
        query = "SELECT label, token_enc FROM cards WHERE user_id = ? AND " + ("is_default = 1" if label is None else "label = ?")
        row = self._db.execute(query, (user_id,) if label is None else (user_id, label)).fetchone()
        return (row["label"], self._open(f"card:{user_id}", row["token_enc"])) if row else None

    # Redaction support ----------------------------------------------------------------------------------------------

    def personal_values(self, user_id: str) -> set[str]:
        """Every personal string this user has given us, for redaction before anything is logged."""
        values = {self.email(user_id)}
        for address in self.addresses(user_id):
            values |= {address[k] for k in ADDRESS_FIELDS if k != "address_country"}
        for row in self._db.execute("SELECT token_enc FROM cards WHERE user_id = ?", (user_id,)):
            values.add(self._open(f"card:{user_id}", row["token_enc"]))
        return {v for v in values if len(v) >= 3}


def _label(label: str) -> str:
    label = label.strip()
    if not 1 <= len(label) <= 40:
        raise VaultError("invalid_label")
    return label


def _hash_password(password: str) -> str:
    salt = os.urandom(16)
    digest = hashlib.scrypt(password.encode(), salt=salt, **SCRYPT)
    return f"scrypt${salt.hex()}${digest.hex()}"


def _check_password(password: str, stored: str) -> bool:
    _, salt, digest = stored.split("$")
    return hmac.compare_digest(hashlib.scrypt(password.encode(), salt=bytes.fromhex(salt), **SCRYPT).hex(), digest)
