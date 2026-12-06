"""RFC 9421 request signatures for the agent door (part 03, 2.1; part 04, 4.3).

Algorithm `ecdsa-p256-sha256`; `keyid` = RFC 7638 thumbprint of the agent JWK. Covered
components: `@method`, `@authority`, `@path`; `@query` when the URL has one;
`content-type` and `content-digest` when there is a body; `idempotency-key` when sent.
`created` is required. `Content-Digest` is `sha-256` (RFC 9530). Built on
`http-message-signatures` 3.1 (see the check `tests/checks/test_httpsig_incoming.py`).

Bodies are filled by task T10; signatures are frozen by T06.
"""

from collections.abc import Callable, Generator, Mapping, Sequence
from dataclasses import dataclass
from typing import Final

import httpx2

SIGNATURE_MAX_AGE_SECONDS: Final = 300
CLOCK_SKEW_SECONDS: Final = 60
DEFAULT_LABEL: Final = "sig1"

type Headers = Mapping[str, str] | Sequence[tuple[str, str]]
"""Request headers: a mapping, or every (name, value) line in order (repeated lines kept)."""
type KeyResolver = Callable[[str], Mapping[str, object] | None]
"""Maps a `keyid` to the agent's public JWK, or None when the key is unknown."""


def content_digest(body: bytes) -> str:
    """Return the `Content-Digest` value for a body: `sha-256=:<base64>:` (RFC 9530)."""
    raise NotImplementedError("T10")


def required_components(method: str, url: str, headers: Headers, body: bytes) -> tuple[str, ...]:
    """Return the components a request must cover: `@method`, `@authority`, `@path`;
    `@query` when `url` has a query; `content-type` and `content-digest` when `body` is
    not empty or a `content-digest` header is present; `idempotency-key` when sent."""
    raise NotImplementedError("T10")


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
        raise NotImplementedError("T10")

    @property
    def keyid(self) -> str:
        """The `keyid` sent: RFC 7638 thumbprint of the key."""
        raise NotImplementedError("T10")

    def auth_flow(self, request: httpx2.Request) -> Generator[httpx2.Request, httpx2.Response]:
        """Sign `request` in place and send it once."""
        raise NotImplementedError("T10")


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
    raise NotImplementedError("T10")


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
    raise NotImplementedError("T10")
