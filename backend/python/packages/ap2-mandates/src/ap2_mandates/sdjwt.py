"""SD-JWT building and resolution (RFC 9901), and the AP2 chain join and split.

Terms (part 04, 2.1): a disclosure is base64url of `[salt, value]` (array element) or
`[salt, name, value]` (object property); its digest is `hashing.sd_hash` over its exact
text. A presentation is `jwt~d1~...~dn~`. A chain is `open[:-1] + "~~" + closed`.

Every token is a compact JWS with `alg` ES256; a header that names another `alg` or
carries its own `jwk` is refused [R10]. Parsing and resolution raise `Ap2Error` with
code `mandate_invalid_signature` unless a caller names another code.
"""

from collections.abc import Iterable, Mapping, Sequence
from dataclasses import dataclass
from typing import Any, Final

from ap2_mandates import errors

ALG: Final = "ES256"
TYP_ROOT: Final = "dc+sd-jwt"
TYP_HOP: Final = "kb+sd-jwt"
HOP_TYPES: Final = frozenset({"kb+sd-jwt", "kb-sd-jwt"})
"""Hop `typ` values the verifier accepts; we emit only `kb+sd-jwt` [D4 row 1]."""
SD_ALG: Final = "sha-256"
MAX_DISCLOSURES: Final = 64
"""At most 64 disclosures per token [R8(c)]; more raises rule `mandate.disclosures`."""
CHAIN_JOIN: Final = "~~"
SALT_BYTES: Final = 16
NONCE_BYTES: Final = 16

type JsonObject = dict[str, Any]


@dataclass(frozen=True, slots=True)
class Disclosure:
    """One disclosure. `text` is the exact base64url string: digests are computed over it
    and it is never re-serialised. `name` is None for the array-element form."""

    text: str
    salt: str
    name: str | None
    value: Any

    @property
    def digest(self) -> str:
        """`sd_hash` of `text`."""
        raise NotImplementedError("T06")


@dataclass(frozen=True, slots=True)
class Jws:
    """A parsed compact JWS whose signature has not been checked."""

    text: str
    header: JsonObject
    payload: JsonObject


@dataclass(frozen=True, slots=True)
class SdJwt:
    """One parsed SD-JWT presentation: its JWS, its disclosures in the order presented,
    and a trailing Key Binding JWT if one was present (our verifier refuses it)."""

    jws: Jws
    disclosures: tuple[Disclosure, ...]
    key_binding: str | None

    @property
    def issuer_jwt(self) -> str:
        """The issuer-signed JWT text (before the first `~`)."""
        raise NotImplementedError("T06")

    @property
    def presentation(self) -> str:
        """`jwt~d1~...~dn~` exactly as presented, without any Key Binding JWT: what
        `sd_hash` and the receipt `reference` are computed over."""
        raise NotImplementedError("T06")

    def resolve(self) -> JsonObject:
        """Return the payload with every disclosure applied (`resolve`)."""
        raise NotImplementedError("T06")

    def content(self) -> JsonObject:
        """Return the one disclosed `delegate_payload` element, resolved.

        The signed payload's `delegate_payload` must be an array of exactly one element
        `{"...": <digest>}` whose disclosure is present and is a JSON object; otherwise
        raises rule `token.delegate_payload`. Disclosure errors raise as `resolve`.
        """
        raise NotImplementedError("T06")


def new_salt() -> str:
    """Return 16 random bytes, base64url without padding."""
    raise NotImplementedError("T06")


def new_nonce() -> str:
    """Return a hop `nonce`: 16 random bytes, base64url without padding [D4 row 3]."""
    raise NotImplementedError("T06")


def property_disclosure(name: str, value: Any, *, salt: str | None = None) -> Disclosure:
    """Build an object-property disclosure `[salt, name, value]`; its digest goes into the
    enclosing object's `_sd`. Raises ValueError for the names `_sd` and `...`."""
    raise NotImplementedError("T06")


def element_disclosure(value: Any, *, salt: str | None = None) -> Disclosure:
    """Build an array-element disclosure `[salt, value]`; the array holds
    `element_placeholder(d)` in its place."""
    raise NotImplementedError("T06")


def element_placeholder(disclosure: Disclosure) -> dict[str, str]:
    """Return `{"...": <digest>}`, the array entry that stands for an element disclosure."""
    raise NotImplementedError("T06")


def conceal_elements(values: Iterable[Any]) -> tuple[list[dict[str, str]], list[Disclosure]]:
    """Make each value its own array-element disclosure; return the placeholder array and
    the disclosures in the same order (for `allowed[]` and `acceptable_items[]`)."""
    raise NotImplementedError("T06")


def parse_disclosure(text: str) -> Disclosure:
    """Parse one disclosure: base64url of a UTF-8 JSON array of 2 or 3 members, a string
    salt (any string: .NET salts are 32 hex digits), and in the 3-member form a string
    name other than `_sd` and `...`.

    Raises `Ap2Error(mandate_invalid_signature, "token.disclosures")`.
    """
    raise NotImplementedError("T06")


def sign_jws(
    header: Mapping[str, Any], payload: Mapping[str, Any], key: Mapping[str, object]
) -> str:
    """Sign a compact JWS with ES256 under a private P-256 JWK (`keys.to_key`).

    `header` gives the other members (`typ`, `kid`); `alg` is always ES256. The payload
    is compact JSON (UTF-8, no spaces). Raises ValueError for a header with `alg` other
    than ES256 or with `jwk`, and for a public key.
    """
    raise NotImplementedError("T06")


def parse_jws(text: str, *, code: str = errors.MANDATE_INVALID_SIGNATURE) -> Jws:
    """Parse a compact JWS without checking its signature.

    Three base64url parts; header and payload JSON objects with no repeated member;
    header `alg` ES256 (rule `token.alg`, which also covers `none` and HS256); no `jwk`
    in the header (rule `token.header`). Other shape errors raise rule `token.format`.
    Raises `Ap2Error(code, rule)`.
    """
    raise NotImplementedError("T06")


def signature_valid(text: str, public_jwk: Mapping[str, object]) -> bool:
    """Say whether the compact JWS verifies with ES256 under the P-256 JWK. A malformed
    JWS or JWK gives False; never raises."""
    raise NotImplementedError("T06")


def parse(text: str) -> SdJwt:
    """Parse one presentation `jwt~d1~...~dn~[kb-jwt]`.

    Checks: the JWS shape (`parse_jws`); no empty disclosure; at most `MAX_DISCLOSURES`
    disclosures (rule `mandate.disclosures` [D3 row 7]); each disclosure parses; a
    trailing part after the last `~` is kept as `key_binding` when it has the shape of
    a compact JWS, else rule `token.format`.
    Raises `Ap2Error(mandate_invalid_signature, rule)`.
    """
    raise NotImplementedError("T06")


def presentation(jwt: str, disclosures: Iterable[Disclosure | str]) -> str:
    """Return `jwt~d1~...~dn~` (just `jwt~` with no disclosure)."""
    raise NotImplementedError("T06")


def build_token(
    *,
    header: Mapping[str, Any],
    content: Mapping[str, Any],
    nested: Sequence[Disclosure],
    key: Mapping[str, object],
    claims: Mapping[str, Any] | None = None,
) -> str:
    """Sign one token and return its presentation `jwt~Dc~D1~...~`.

    `Dc` is a new array-element disclosure of `content` (which already holds the
    placeholders and `_sd` digests of `nested`). Payload:
    `{"delegate_payload":[{"...":<digest of Dc>}],"_sd_alg":"sha-256", **claims}`.
    Disclosures follow the JWT with `Dc` first, then `nested` in the order given
    [D4 row 4]. Raises ValueError for more than 63 nested disclosures or a claim named
    `delegate_payload` or `_sd_alg`.
    """
    raise NotImplementedError("T06")


def build_root(
    content: Mapping[str, Any],
    nested: Sequence[Disclosure],
    *,
    key: Mapping[str, object],
) -> str:
    """Build a root token: header `{"alg":"ES256","typ":"dc+sd-jwt","kid":<thumbprint>}`,
    no top-level claim besides `delegate_payload` and `_sd_alg`. Returns its
    presentation."""
    raise NotImplementedError("T06")


def build_hop(
    content: Mapping[str, Any],
    nested: Sequence[Disclosure],
    *,
    key: Mapping[str, object],
    open_presentation: str,
    iat: int,
    aud: str,
    nonce: str,
) -> str:
    """Build a closing hop: header `{"alg":"ES256","typ":"kb+sd-jwt"}`, binding claims
    `sd_hash` (hash of `open_presentation`, which must end in `~`), `iat`, `aud`, `nonce`.
    Returns its presentation (not the chain; see `join_chain`)."""
    raise NotImplementedError("T06")


def join_chain(open_presentation: str, closed_presentation: str) -> str:
    """Return `open_presentation[:-1] + "~~" + closed_presentation` [M Mandates.cs:66-67].
    Raises ValueError when `open_presentation` does not end in `~`."""
    raise NotImplementedError("T06")


def split_chain(chain: str) -> list[str]:
    """Split on `~~` and give every part but the last its `~` back, unless that part
    ends in a Key Binding JWT (then it is left as it is) [M SdJwt.cs:55-74]."""
    raise NotImplementedError("T06")


def issuer_jwt(text: str) -> str:
    """Return the text before the first `~` of a presentation or chain: the issuer JWT of
    its first token (check 3 hashes it)."""
    raise NotImplementedError("T06")


def resolve(payload: Mapping[str, Any], disclosures: Sequence[Disclosure]) -> JsonObject:
    """Apply disclosures to a verified payload by RFC 9901, section 7.1.

    `_sd_alg` must be absent or `sha-256` and appears only at the top level, where it is
    removed. In each object, each `_sd` digest with a disclosure adds that claim; in each
    array, each `{"...": digest}` element with a disclosure is replaced by its value and
    one without is removed (an undisclosed element counts as absent). Inserted values
    are processed in turn (nested `_sd`). Refused, rule `token.disclosures`: two
    disclosures with one digest; a digest met twice in the payload; a disclosure that
    nothing references; a property disclosure met in an array or an element disclosure
    met in `_sd`; a claim name that already exists (shadowing) or is `_sd` or `...`;
    an `_sd` that is not an array of strings.
    """
    raise NotImplementedError("T06")
