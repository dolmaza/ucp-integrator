"""RFC 9421 HTTP message signatures and RFC 9530 Content-Digest, as the UCP merchant's gate expects them."""

import base64
import hashlib
import hmac
import json
import os
import re
from collections.abc import Mapping
from dataclasses import dataclass, field
from pathlib import Path

from cryptography.exceptions import InvalidSignature
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import ec, ed25519
from cryptography.hazmat.primitives.asymmetric.utils import decode_dss_signature, encode_dss_signature


def _b64url(data: bytes) -> str:
    return base64.urlsafe_b64encode(data).rstrip(b"=").decode()


@dataclass(frozen=True)
class Message:
    """An HTTP request or response as RFC 9421 sees it. Header names are lower case; query has no leading '?'."""

    method: str | None = None
    authority: str | None = None
    path: str | None = None
    query: str | None = None
    status: int | None = None
    headers: Mapping[str, str] = field(default_factory=dict)


class SigningKey:
    """A private key that signs RFC 9421 bases: ES256 (P-256) or Ed25519. ECDSA output is raw r||s, never DER."""

    def __init__(self, private_key: ec.EllipticCurvePrivateKey | ed25519.Ed25519PrivateKey, kid: str | None = None):
        if isinstance(private_key, ec.EllipticCurvePrivateKey) and not isinstance(private_key.curve, ec.SECP256R1):
            raise ValueError("only P-256 EC keys are supported")
        self._key = private_key
        self.kid = kid or jwk_thumbprint(self.public_jwk())

    @classmethod
    def from_pem(cls, pem: bytes, kid: str | None = None) -> "SigningKey":
        return cls(serialization.load_pem_private_key(pem, password=None), kid)

    @classmethod
    def load_or_create(cls, path: Path) -> "SigningKey":
        """Loads the P-256 key at `path`, generating it (mode 0600) on first run."""
        if not path.exists():
            path.parent.mkdir(parents=True, exist_ok=True)
            pem = ec.generate_private_key(ec.SECP256R1()).private_bytes(
                serialization.Encoding.PEM, serialization.PrivateFormat.PKCS8, serialization.NoEncryption()
            )
            fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
            with os.fdopen(fd, "wb") as file:
                file.write(pem)
        return cls.from_pem(path.read_bytes())

    def jwk(self) -> dict[str, str]:
        """The public JWK to publish in the profile's keys[]."""
        alg = "EdDSA" if self.public_jwk()["kty"] == "OKP" else "ES256"
        return {**self.public_jwk(), "kid": self.kid, "alg": alg, "use": "sig"}

    def public_jwk(self) -> dict[str, str]:
        public = self._key.public_key()
        if isinstance(public, ed25519.Ed25519PublicKey):
            raw = public.public_bytes(serialization.Encoding.Raw, serialization.PublicFormat.Raw)
            return {"kty": "OKP", "crv": "Ed25519", "x": _b64url(raw)}
        numbers = public.public_numbers()
        return {"kty": "EC", "crv": "P-256", "x": _b64url(numbers.x.to_bytes(32)), "y": _b64url(numbers.y.to_bytes(32))}

    def sign(self, data: bytes) -> bytes:
        if isinstance(self._key, ed25519.Ed25519PrivateKey):
            return self._key.sign(data)
        r, s = decode_dss_signature(self._key.sign(data, ec.ECDSA(hashes.SHA256())))
        return r.to_bytes(32) + s.to_bytes(32)


def jwk_thumbprint(jwk: Mapping[str, str]) -> str:
    """RFC 7638 SHA-256 thumbprint over the required members, base64url without padding."""
    members = {"EC": ("crv", "kty", "x", "y"), "OKP": ("crv", "kty", "x")}[jwk["kty"]]
    canonical = json.dumps({m: jwk[m] for m in members}, separators=(",", ":"))
    return _b64url(hashlib.sha256(canonical.encode()).digest())


def sign(
    key: SigningKey,
    message: Message,
    components: list[str],
    *,
    created: int,
    expires: int | None = None,
    label: str = "sig1",
) -> dict[str, str]:
    """Signs the covered components and returns the Signature-Input and Signature headers to add."""
    params: dict[str, int | str] = {"created": created}
    if expires is not None:
        params["expires"] = expires
    params["keyid"] = key.kid
    signature = key.sign(signature_base(message, components, params).encode("ascii"))
    return {
        "Signature-Input": f"{label}={signature_params(components, params)}",
        "Signature": f"{label}=:{base64.b64encode(signature).decode()}:",
    }


class SignatureError(Exception):
    """A response signature is missing, malformed, stale or wrong."""


class UnknownKeyError(SignatureError):
    def __init__(self, kid: str):
        super().__init__(f"no key with kid {kid}")
        self.kid = kid


RESPONSE_COVERAGE = ("@status", "content-digest", "content-type")

_INPUT_MEMBER = re.compile(r'([a-z*][a-z0-9_.*-]*)=\(((?:"[^"]*"(?: "[^"]*")*)?)\)((?:;[a-z][a-z0-9_.*-]*=(?:"[^"]*"|-?\d+))*)')
_SIGNATURE_MEMBER = re.compile(r"([a-z*][a-z0-9_.*-]*)=:([A-Za-z0-9+/=]*):")
_PARAM = re.compile(r';([a-z][a-z0-9_.*-]*)=(?:"([^"]*)"|(-?\d+))')


def verify_response(status: int, headers: Mapping[str, str], body: bytes, keys: list[Mapping[str, str]]) -> str:
    """Checks a response signature over @status, content-digest and content-type, and the digest against the body.

    Header names must be lower case. Returns the kid that verified; raises UnknownKeyError when no key in `keys`
    has the signer's kid, so the caller can re-fetch the profile once.
    """
    signature_input, signature_header = headers.get("signature-input"), headers.get("signature")
    if not signature_input or not signature_header:
        raise SignatureError("response is not signed")
    if not _digest_matches(headers.get("content-digest"), body):
        raise SignatureError("content-digest does not match the body")

    message = Message(status=status, headers=headers)
    unknown: UnknownKeyError | None = None
    for parsed in parse_signatures(signature_input, signature_header):
        kid = parsed.params.get("keyid")
        if not isinstance(kid, str) or not set(RESPONSE_COVERAGE) <= set(parsed.components):
            continue
        key = next((k for k in keys if k.get("kid") == kid), None)
        if key is None:
            unknown = UnknownKeyError(kid)
            continue
        if verify_signature(key, message, parsed):
            return kid
    raise unknown or SignatureError("no response signature verified")


@dataclass(frozen=True)
class ParsedSignature:
    label: str
    components: list[str]
    params: dict[str, int | str]
    signature: bytes


def parse_signatures(signature_input: str, signature: str) -> list[ParsedSignature]:
    """The Signature-Input members that have a matching Signature member. Component parameters are not supported."""
    signatures = {label: value for label, value in _SIGNATURE_MEMBER.findall(signature)}
    parsed = []
    for label, inner, raw_params in _INPUT_MEMBER.findall(signature_input):
        if label in signatures:
            params: dict[str, int | str] = {k: (s if i == "" else int(i)) for k, s, i in _PARAM.findall(raw_params)}
            parsed.append(ParsedSignature(label, re.findall(r'"([^"]*)"', inner), params, base64.b64decode(signatures[label])))
    return parsed


def verify_signature(jwk: Mapping[str, str], message: Message, parsed: ParsedSignature) -> bool:
    try:
        base = signature_base(message, parsed.components, parsed.params).encode("ascii")
    except ValueError:
        return False
    return _verify(jwk, base, parsed.signature)


def _verify(jwk: Mapping[str, str], data: bytes, signature: bytes) -> bool:
    try:
        if jwk.get("kty") == "OKP" and jwk.get("crv") == "Ed25519":
            ed25519.Ed25519PublicKey.from_public_bytes(_b64url_decode(jwk["x"])).verify(signature, data)
            return True
        curve, hash_algorithm, size = {"P-256": (ec.SECP256R1(), hashes.SHA256(), 32), "P-384": (ec.SECP384R1(), hashes.SHA384(), 48)}[
            jwk["crv"]
        ]
        if jwk.get("kty") != "EC" or len(signature) != 2 * size:
            return False
        public = ec.EllipticCurvePublicNumbers(
            int.from_bytes(_b64url_decode(jwk["x"])), int.from_bytes(_b64url_decode(jwk["y"])), curve
        ).public_key()
        der = encode_dss_signature(int.from_bytes(signature[:size]), int.from_bytes(signature[size:]))
        public.verify(der, data, ec.ECDSA(hash_algorithm))
        return True
    except (InvalidSignature, KeyError, ValueError):
        return False


def _digest_matches(header: str | None, body: bytes) -> bool:
    for algorithm, value in re.findall(r"(sha-256|sha-512)=:([A-Za-z0-9+/=]*):", header or ""):
        expected = hashlib.new(algorithm.replace("-", ""), body).digest()
        return hmac.compare_digest(base64.b64decode(value), expected)
    return False


def _b64url_decode(text: str) -> bytes:
    return base64.urlsafe_b64decode(text + "=" * (-len(text) % 4))


def content_digest(body: bytes) -> str:
    return f"sha-256=:{base64.b64encode(hashlib.sha256(body).digest()).decode()}:"


def signature_params(components: list[str], params: Mapping[str, int | str]) -> str:
    inner = " ".join(f'"{c}"' for c in components)
    rendered = "".join(f";{k}={v}" if isinstance(v, int) else f';{k}="{v}"' for k, v in params.items())
    return f"({inner}){rendered}"


def signature_base(message: Message, components: list[str], params: Mapping[str, int | str]) -> str:
    lines = [f'"{c}": {_component_value(message, c)}' for c in components]
    lines.append(f'"@signature-params": {signature_params(components, params)}')
    return "\n".join(lines)


def _component_value(message: Message, name: str) -> str:
    derived = {
        "@method": message.method,
        "@authority": message.authority,
        "@path": message.path,
        "@query": None if message.query is None else f"?{message.query}",
        "@status": None if message.status is None else str(message.status),
    }
    value = derived.get(name) if name.startswith("@") else message.headers.get(name)
    if value is None:
        raise ValueError(f"component {name} is not present in the message")
    return value
