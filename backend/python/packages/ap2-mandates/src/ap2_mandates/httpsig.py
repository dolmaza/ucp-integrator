"""RFC 9421 request signatures for the agent door (part 03, 2.1; part 04, 4.3).

Algorithm `ecdsa-p256-sha256`; `keyid` = RFC 7638 thumbprint of the agent JWK. Covered
components: `@method`, `@authority`, `@path`; `@query` when the URL has one;
`content-type` and `content-digest` when there is a body; `idempotency-key` when sent.
`created` is required. `Content-Digest` is `sha-256` (RFC 9530). Built on
`http-message-signatures` 3.1 (see the check `tests/checks/test_httpsig_incoming.py`).

Bodies are filled by task T10; signatures are frozen by T06.
"""

import datetime
import time
from collections.abc import Callable, Generator, Iterable, Mapping, Sequence
from dataclasses import dataclass
from typing import Any, Final, NoReturn
from urllib.parse import urlsplit

import httpx2
from cryptography.hazmat.primitives.asymmetric import ec
from http_message_signatures import (
    ContentDigest,
    HTTPMessageSignaturesException,
    HTTPMessageSigner,
    HTTPMessageVerifier,
    MappingKeyResolver,
)
from http_message_signatures.algorithms import ECDSA_P256_SHA256
from http_message_signatures.httpx2 import adapt_message
from http_sf.compat import Dictionary, InnerList, Item

from ap2_mandates import b64, errors, hashing, keys

SIGNATURE_MAX_AGE_SECONDS: Final = 300
CLOCK_SKEW_SECONDS: Final = 60
DEFAULT_LABEL: Final = "sig1"

type Headers = Mapping[str, str] | Sequence[tuple[str, str]]
"""Request headers: a mapping, or every (name, value) line in order (repeated lines kept)."""
type KeyResolver = Callable[[str], Mapping[str, object] | None]
"""Maps a `keyid` to the agent's public JWK, or None when the key is unknown."""


def content_digest(body: bytes) -> str:
    """Return the `Content-Digest` value for a body: `sha-256=:<base64>:` (RFC 9530)."""
    return ContentDigest.create(body)


def required_components(method: str, url: str, headers: Headers, body: bytes) -> tuple[str, ...]:
    """Return the components a request must cover: `@method`, `@authority`, `@path`;
    `@query` when `url` has a query; `content-type` and `content-digest` when `body` is
    not empty or a `content-digest` header is present; `idempotency-key` when sent."""
    present = {name.lower() for name, _ in _lines(headers)}
    components = ["@method", "@authority", "@path"]
    if urlsplit(url).query:
        components.append("@query")
    if body or _DIGEST in present:
        components += ["content-type", _DIGEST]
    if _IDEMPOTENCY_KEY in present:
        components.append(_IDEMPOTENCY_KEY)
    return tuple(components)


class SignAuth(httpx2.Auth):
    """`httpx2` auth that signs every request with the agent's private P-256 JWK.

    Adds `Content-Digest` when there is a body, then `Signature-Input` and `Signature`
    under `label`, covering `required_components`, with `created` = now and
    `keyid` = the key's thumbprint. With `include_alg=False` no `alg` parameter is sent
    (an agent whose key also signs UCP requests) [N14(10)].
    Use: `httpx2.AsyncClient(auth=SignAuth(agent_key))`.
    Raises ValueError at construction for a public or non-P-256 key.
    """

    requires_request_body = True

    def __init__(
        self,
        private_jwk: Mapping[str, object],
        *,
        include_alg: bool = True,
        label: str = DEFAULT_LABEL,
    ) -> None:
        if not keys.is_private(private_jwk):
            raise ValueError("signing needs a private key")
        self._keyid = hashing.thumbprint(private_jwk)
        private_key = _private_key(private_jwk)
        self._signer = HTTPMessageSigner(
            signature_algorithm=ECDSA_P256_SHA256,
            key_resolver=MappingKeyResolver(
                public_keys={}, private_keys={self._keyid: private_key}
            ),
        )
        self._include_alg = include_alg
        self._label = label

    @property
    def keyid(self) -> str:
        """The `keyid` sent: RFC 7638 thumbprint of the key."""
        return self._keyid

    def auth_flow(self, request: httpx2.Request) -> Generator[httpx2.Request, httpx2.Response]:
        """Sign `request` in place and send it once."""
        body = request.content
        url = str(request.url)
        lines = [(name, value) for name, value in request.headers.multi_items()]
        has_digest = any(name.lower() == _DIGEST for name, _ in lines)
        self._signer.sign(
            adapt_message(request),
            key_id=self._keyid,
            label=self._label,
            include_alg=self._include_alg,
            covered_component_ids=required_components(request.method, url, lines, body),
            body=body if body or has_digest else None,
            use_existing_digest=has_digest,
        )
        yield request


@dataclass(frozen=True, slots=True)
class VerifiedRequest:
    """A request whose signature verified: the resolved `keyid`, `created` (epoch
    seconds), the covered component ids, and the label."""

    keyid: str
    created: int
    covered_components: tuple[str, ...]
    label: str


def signature_keyid(headers: Headers) -> str:
    """Return the `keyid` of the one signature in `Signature-Input`, without verifying,
    so an async caller can look the key up first and then call `verify_request`.

    Raises `Ap2Error`: `signature_missing` when `Signature` or `Signature-Input` is
    absent; `signature_invalid` rule `signature.multiple` for two labels;
    `signature_invalid` when the header does not parse or has no `keyid`.
    """
    _, inputs = _one_signature(_combined(headers))
    return _keyid_of(inputs)


def verify_request(
    method: str,
    url: str,
    headers: Headers,
    body: bytes,
    resolve_key: KeyResolver,
    *,
    max_age_seconds: int = SIGNATURE_MAX_AGE_SECONDS,
) -> VerifiedRequest:
    """Verify an incoming agent-door request (layer checks 0a and 0b).

    In order: `Content-Digest` matches the raw body (`digest_mismatch`); exactly one
    signature is present (`signature_missing`; two labels: `signature_invalid`, rule
    `signature.multiple`); `resolve_key(keyid)` gives a key (`key_not_found`); it covers
    `required_components` (`signature_invalid`, rule `signature.components`, which also
    covers `content-digest` present but not covered); `created` present, at most
    `max_age_seconds` old and at most `CLOCK_SKEW_SECONDS` in the future
    (`signature_invalid`, rule `signature.created`, the message giving the server's time
    and the allowed age); the signature verifies (`signature_invalid`).
    Raises `Ap2Error`. `url` is the full request URL as received.
    """
    lines = _lines(headers)
    fields = _combined(lines)
    _check_digest(fields.get(_DIGEST), body)
    label, inputs = _one_signature(fields)
    keyid = _keyid_of(inputs)
    public_jwk = resolve_key(keyid)
    if public_jwk is None:
        raise errors.Ap2Error(errors.KEY_NOT_FOUND, None, "no agent key is known for this keyid")
    try:
        public_key = _public_key(public_jwk)
    except ValueError:
        _invalid(None, "the agent key is not a P-256 key")
    covered = _covered(inputs)
    required = required_components(method, url, lines, body)
    missing = [name for name in required if name not in covered]
    if missing:
        _invalid(
            errors.RULE_SIGNATURE_COMPONENTS,
            f"the signature must cover {', '.join(missing)}",
        )
    created = _check_created(inputs, max_age_seconds)
    verifier = _Verifier(
        signature_algorithm=ECDSA_P256_SHA256,
        key_resolver=MappingKeyResolver(public_keys={keyid: public_key}, private_keys={}),
    )
    message = _Message(method=method.upper(), url=url, headers=_Lines(lines))
    try:
        verifier.verify(message, max_age=None, require_components=required, body=body)
    except HTTPMessageSignaturesException:
        _invalid(None, "the request signature does not verify")
    return VerifiedRequest(
        keyid=keyid, created=created, covered_components=tuple(covered), label=label
    )


_DIGEST: Final = "content-digest"
_IDEMPOTENCY_KEY: Final = "idempotency-key"
_SIGNATURE: Final = "signature"
_SIGNATURE_INPUT: Final = "signature-input"
_DIGEST_ALG: Final = "sha-256"


class _Verifier(HTTPMessageVerifier):
    """The library verifier with this layer's clock skew; `created` is checked first by
    `_check_created`, so the library's own window never refuses a request we accept."""

    max_clock_skew = datetime.timedelta(seconds=CLOCK_SKEW_SECONDS)


@dataclass(frozen=True, slots=True)
class _Lines:
    """Header lines in the shape the library reads (`items()` with repeated lines)."""

    lines: tuple[tuple[str, str], ...]

    def items(self) -> Iterable[tuple[str, str]]:
        return self.lines


@dataclass(frozen=True, slots=True)
class _Message:
    method: str
    url: str
    headers: _Lines


def _lines(headers: Headers) -> tuple[tuple[str, str], ...]:
    """Every header line in order. A mapping is read through `items()`, which keeps
    repeated lines for Starlette and httpx2 headers."""
    pairs: Iterable[Any] = headers.items() if isinstance(headers, Mapping) else headers
    return tuple((str(name), str(value)) for name, value in pairs)


def _combined(headers: Headers | tuple[tuple[str, str], ...]) -> dict[str, str]:
    """Lower-case name to value; repeated lines joined with `, ` (RFC 9110, 5.3)."""
    fields: dict[str, list[str]] = {}
    for name, value in _lines(headers):
        fields.setdefault(name.lower(), []).append(value.strip(" \t"))
    return {name: ", ".join(values) for name, values in fields.items()}


def _invalid(rule: str | None, message: str) -> NoReturn:
    raise errors.Ap2Error(errors.SIGNATURE_INVALID, rule, message)


def _check_digest(value: str | None, body: bytes) -> None:
    """Check 0a: a `Content-Digest` must hold a `sha-256` member and every member must
    match the raw body. A body without the header is a mismatch too."""
    if value is None:
        if body:
            raise errors.Ap2Error(
                errors.DIGEST_MISMATCH, None, "a request with a body needs Content-Digest"
            )
        return
    try:
        members = ContentDigest._parse(value)  # noqa: SLF001 - the library's own RFC 9530 parser
        ContentDigest.verify(value, body)
    except HTTPMessageSignaturesException:
        raise errors.Ap2Error(
            errors.DIGEST_MISMATCH, None, "Content-Digest does not match the body"
        ) from None
    if _DIGEST_ALG not in members:
        raise errors.Ap2Error(errors.DIGEST_MISMATCH, None, "Content-Digest needs a sha-256 member")


def _parse_dictionary(value: str) -> Dictionary:
    try:
        return HTTPMessageVerifier._parse_signature_dictionary(value)  # noqa: SLF001 - library parser
    except Exception:  # noqa: BLE001 - any parse failure is a malformed header
        _invalid(None, "the signature headers do not parse")


def _one_signature(fields: Mapping[str, str]) -> tuple[str, InnerList]:
    """Return the label and `Signature-Input` member of the one signature."""
    if _SIGNATURE not in fields or _SIGNATURE_INPUT not in fields:
        raise errors.Ap2Error(errors.SIGNATURE_MISSING, None, "the request is not signed")
    inputs = _parse_dictionary(fields[_SIGNATURE_INPUT])
    signatures = _parse_dictionary(fields[_SIGNATURE])
    if not inputs or not signatures:
        raise errors.Ap2Error(errors.SIGNATURE_MISSING, None, "the request is not signed")
    if len(inputs) > 1 or len(signatures) > 1:
        _invalid(errors.RULE_SIGNATURE_MULTIPLE, "a request may carry one signature only")
    label = next(iter(inputs))
    if label not in signatures:
        _invalid(None, "Signature and Signature-Input have different labels")
    member = inputs[label]
    if not isinstance(member, InnerList):
        _invalid(None, "Signature-Input is not an inner list")
    return label, member


def _keyid_of(inputs: InnerList) -> str:
    keyid = inputs.params.get("keyid")
    if not isinstance(keyid, str) or not keyid:
        _invalid(None, "the signature has no keyid")
    return keyid


def _covered(inputs: InnerList) -> list[str]:
    """Covered component names; a component with parameters keeps its serialised form
    and so never counts as the plain component."""
    names: list[str] = []
    for item in inputs:
        if not isinstance(item, Item) or not isinstance(item.value, str):
            _invalid(None, "a covered component is not a string")
        names.append(item.value if not item.params else str(item))
    return names


def _check_created(inputs: InnerList, max_age_seconds: int) -> int:
    created = inputs.params.get("created")
    now = int(time.time())
    window = (
        f"server time {now}, allowed age {max_age_seconds} s, "
        f"allowed clock skew {CLOCK_SKEW_SECONDS} s"
    )
    if type(created) is not int:
        _invalid(errors.RULE_SIGNATURE_CREATED, f"the signature needs created ({window})")
    if created < now - max_age_seconds:
        _invalid(errors.RULE_SIGNATURE_CREATED, f"created {created} is too old ({window})")
    if created > now + CLOCK_SKEW_SECONDS:
        _invalid(errors.RULE_SIGNATURE_CREATED, f"created {created} is in the future ({window})")
    return created


def _coordinate(jwk: Mapping[str, object], name: str) -> int:
    return int.from_bytes(b64.decode(str(jwk[name])), "big")


def _public_key(jwk: Mapping[str, object]) -> ec.EllipticCurvePublicKey:
    hashing.thumbprint(jwk)
    numbers = ec.EllipticCurvePublicNumbers(
        _coordinate(jwk, "x"), _coordinate(jwk, "y"), ec.SECP256R1()
    )
    return numbers.public_key()


def _private_key(jwk: Mapping[str, object]) -> ec.EllipticCurvePrivateKey:
    private_key = ec.derive_private_key(_coordinate(jwk, "d"), ec.SECP256R1())
    if private_key.public_key() != _public_key(jwk):
        raise ValueError("the private key does not match its x and y")
    return private_key
