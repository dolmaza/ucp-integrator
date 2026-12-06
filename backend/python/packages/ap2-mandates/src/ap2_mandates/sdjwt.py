"""SD-JWT building and resolution (RFC 9901), and the AP2 chain join and split.

Terms (part 04, 2.1): a disclosure is base64url of `[salt, value]` (array element) or
`[salt, name, value]` (object property); its digest is `hashing.sd_hash` over its exact
text. A presentation is `jwt~d1~...~dn~`. A chain is `open[:-1] + "~~" + closed`.

Every token is a compact JWS with `alg` ES256; a header that names another `alg` or
carries its own `jwk` is refused [R10]. Parsing and resolution raise `Ap2Error` with
code `mandate_invalid_signature` unless a caller names another code. Error messages
never carry token text.
"""

import json
import secrets
from collections.abc import Iterable, Mapping, Sequence
from dataclasses import dataclass
from typing import Any, Final, NoReturn

from joserfc import jws as jose_jws

from ap2_mandates import b64, errors, hashing, keys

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

_PLACEHOLDER: Final = "..."
_SD: Final = "_sd"
_SD_ALG_CLAIM: Final = "_sd_alg"
_DELEGATE_PAYLOAD: Final = "delegate_payload"
_FORBIDDEN_NAMES: Final = frozenset({_SD, _PLACEHOLDER})
_MAX_DEPTH: Final = 64


def _fail(rule: str, message: str, code: str = errors.MANDATE_INVALID_SIGNATURE) -> NoReturn:
    raise errors.Ap2Error(code, rule, message)


def _unique_members(pairs: list[tuple[str, Any]]) -> dict[str, Any]:
    result: dict[str, Any] = {}
    for name, value in pairs:
        if name in result:
            raise ValueError("repeated JSON member")
        result[name] = value
    return result


def _no_constant(_: str) -> NoReturn:
    raise ValueError("NaN and Infinity are not JSON")


def _loads(data: bytes) -> Any:
    """Parse strict UTF-8 JSON: no repeated member, no NaN or Infinity."""
    try:
        return json.loads(
            data.decode("utf-8"), object_pairs_hook=_unique_members, parse_constant=_no_constant
        )
    except (ValueError, RecursionError) as exc:
        raise ValueError("not strict JSON") from exc


def _dumps(value: Any) -> bytes:
    return json.dumps(value, separators=(",", ":"), ensure_ascii=False).encode("utf-8")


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
        return hashing.sd_hash(self.text)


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
        return self.jws.text

    @property
    def presentation(self) -> str:
        """`jwt~d1~...~dn~` exactly as presented, without any Key Binding JWT: what
        `sd_hash` and the receipt `reference` are computed over."""
        return presentation(self.jws.text, self.disclosures)

    def resolve(self) -> JsonObject:
        """Return the payload with every disclosure applied (`resolve`)."""
        return resolve(self.jws.payload, self.disclosures)

    def content(self) -> JsonObject:
        """Return the one disclosed `delegate_payload` element, resolved.

        The signed payload's `delegate_payload` must be an array of exactly one element
        `{"...": <digest>}` whose disclosure is present and is a JSON object; otherwise
        raises rule `token.delegate_payload`. Disclosure errors raise as `resolve`.
        """
        resolved = self.resolve()
        signed = self.jws.payload.get(_DELEGATE_PAYLOAD)
        disclosed = resolved.get(_DELEGATE_PAYLOAD)
        if (
            not isinstance(signed, list)
            or len(signed) != 1
            or not _is_placeholder(signed[0])
            or not isinstance(disclosed, list)
            or len(disclosed) != 1
            or not isinstance(disclosed[0], dict)
        ):
            _fail(
                errors.RULE_TOKEN_DELEGATE_PAYLOAD,
                "a token must carry exactly one disclosed delegate_payload object",
            )
        return disclosed[0]


def _is_placeholder(value: object) -> bool:
    return isinstance(value, dict) and len(value) == 1 and _PLACEHOLDER in value


def new_salt() -> str:
    """Return 16 random bytes, base64url without padding."""
    return b64.encode(secrets.token_bytes(SALT_BYTES))


def new_nonce() -> str:
    """Return a hop `nonce`: 16 random bytes, base64url without padding [D4 row 3]."""
    return b64.encode(secrets.token_bytes(NONCE_BYTES))


def _disclosure(members: list[Any]) -> Disclosure:
    text = b64.encode(_dumps(members))
    if len(members) == 3:
        return Disclosure(text=text, salt=members[0], name=members[1], value=members[2])
    return Disclosure(text=text, salt=members[0], name=None, value=members[1])


def property_disclosure(name: str, value: Any, *, salt: str | None = None) -> Disclosure:
    """Build an object-property disclosure `[salt, name, value]`; its digest goes into the
    enclosing object's `_sd`. Raises ValueError for the names `_sd` and `...`."""
    if name in _FORBIDDEN_NAMES:
        raise ValueError(f"a disclosure may not name the claim {name}")
    return _disclosure([salt or new_salt(), name, value])


def element_disclosure(value: Any, *, salt: str | None = None) -> Disclosure:
    """Build an array-element disclosure `[salt, value]`; the array holds
    `element_placeholder(d)` in its place."""
    return _disclosure([salt or new_salt(), value])


def element_placeholder(disclosure: Disclosure) -> dict[str, str]:
    """Return `{"...": <digest>}`, the array entry that stands for an element disclosure."""
    if disclosure.name is not None:
        raise ValueError("an object-property disclosure has no array placeholder")
    return {_PLACEHOLDER: disclosure.digest}


def conceal_elements(values: Iterable[Any]) -> tuple[list[dict[str, str]], list[Disclosure]]:
    """Make each value its own array-element disclosure; return the placeholder array and
    the disclosures in the same order (for `allowed[]` and `acceptable_items[]`)."""
    disclosures = [element_disclosure(value) for value in values]
    return [element_placeholder(d) for d in disclosures], disclosures


def parse_disclosure(text: str) -> Disclosure:
    """Parse one disclosure: base64url of a UTF-8 JSON array of 2 or 3 members, a string
    salt (any string: .NET salts are 32 hex digits), and in the 3-member form a string
    name other than `_sd` and `...`.

    Raises `Ap2Error(mandate_invalid_signature, "token.disclosures")`.
    """
    try:
        members = _loads(b64.decode(text))
    except ValueError:
        _fail(errors.RULE_TOKEN_DISCLOSURES, "a disclosure is not base64url JSON")
    if not isinstance(members, list) or len(members) not in (2, 3):
        _fail(errors.RULE_TOKEN_DISCLOSURES, "a disclosure is not an array of 2 or 3 members")
    if not isinstance(members[0], str):
        _fail(errors.RULE_TOKEN_DISCLOSURES, "a disclosure salt is not a string")
    if len(members) == 2:
        return Disclosure(text=text, salt=members[0], name=None, value=members[1])
    name = members[1]
    if not isinstance(name, str) or name in _FORBIDDEN_NAMES:
        _fail(errors.RULE_TOKEN_DISCLOSURES, "a disclosure does not name an allowed claim")
    return Disclosure(text=text, salt=members[0], name=name, value=members[2])


def sign_jws(
    header: Mapping[str, Any], payload: Mapping[str, Any], key: Mapping[str, object]
) -> str:
    """Sign a compact JWS with ES256 under a private P-256 JWK (`keys.to_key`).

    `header` gives the other members (`typ`, `kid`); `alg` is always ES256. The payload
    is compact JSON (UTF-8, no spaces). Raises ValueError for a header with `alg` other
    than ES256 or with `jwk`, and for a public key.
    """
    if header.get("alg", ALG) != ALG:
        raise ValueError("only ES256 is signed")
    if "jwk" in header:
        raise ValueError("a header may not carry its own jwk")
    if not keys.is_private(key):
        raise ValueError("signing needs a private key")
    protected = {"alg": ALG} | {name: value for name, value in header.items() if name != "alg"}
    return jose_jws.serialize_compact(
        protected, _dumps(dict(payload)), keys.to_key(key), algorithms=[ALG]
    )


def parse_jws(text: str, *, code: str = errors.MANDATE_INVALID_SIGNATURE) -> Jws:
    """Parse a compact JWS without checking its signature.

    Three base64url parts; header and payload JSON objects with no repeated member;
    header `alg` ES256 (rule `token.alg`, which also covers `none` and HS256); no `jwk`
    in the header (rule `token.header`). Other shape errors raise rule `token.format`.
    Raises `Ap2Error(code, rule)`.
    """
    parts = text.split(".")
    if len(parts) != 3 or not all(parts):
        _fail(errors.RULE_TOKEN_FORMAT, "a token is not a compact JWS", code)
    try:
        header = _loads(b64.decode(parts[0]))
        payload = _loads(b64.decode(parts[1]))
        b64.decode(parts[2])
    except ValueError:
        _fail(errors.RULE_TOKEN_FORMAT, "a token is not a compact JWS", code)
    if not isinstance(header, dict) or not isinstance(payload, dict):
        _fail(errors.RULE_TOKEN_FORMAT, "a token header or payload is not a JSON object", code)
    if header.get("alg") != ALG:
        _fail(errors.RULE_TOKEN_ALG, "a token must be signed with ES256", code)
    if "jwk" in header:
        _fail(errors.RULE_TOKEN_HEADER, "a token header may not carry its own jwk", code)
    return Jws(text=text, header=header, payload=payload)


def signature_valid(text: str, public_jwk: Mapping[str, object]) -> bool:
    """Say whether the compact JWS verifies with ES256 under the P-256 JWK. A malformed
    JWS or JWK gives False; never raises."""
    try:
        jose_jws.deserialize_compact(text, keys.to_key(public_jwk), algorithms=[ALG])
    except Exception:  # noqa: BLE001 - any failure of a foreign key or token is "invalid"
        return False
    return True


def parse(text: str) -> SdJwt:
    """Parse one presentation `jwt~d1~...~dn~[kb-jwt]`.

    Checks: the JWS shape (`parse_jws`); no empty disclosure; at most `MAX_DISCLOSURES`
    disclosures (rule `mandate.disclosures` [D3 row 7]); each disclosure parses; a
    trailing part after the last `~` is kept as `key_binding` when it has the shape of
    a compact JWS, else rule `token.format`.
    Raises `Ap2Error(mandate_invalid_signature, rule)`.
    """
    if "~" not in text:
        _fail(errors.RULE_TOKEN_FORMAT, "a token is not an SD-JWT presentation")
    parts = text.split("~")
    jws = parse_jws(parts[0])
    texts = parts[1:-1]
    if any(not part for part in texts):
        _fail(errors.RULE_TOKEN_FORMAT, "a token has an empty disclosure")
    if len(texts) > MAX_DISCLOSURES:
        _fail(
            errors.RULE_MANDATE_DISCLOSURES, f"a token has more than {MAX_DISCLOSURES} disclosures"
        )
    key_binding = parts[-1] or None
    if key_binding is not None and (key_binding.count(".") != 2 or not all(key_binding.split("."))):
        _fail(errors.RULE_TOKEN_FORMAT, "a token ends in something that is not a JWS")
    return SdJwt(
        jws=jws,
        disclosures=tuple(parse_disclosure(part) for part in texts),
        key_binding=key_binding,
    )


def presentation(jwt: str, disclosures: Iterable[Disclosure | str]) -> str:
    """Return `jwt~d1~...~dn~` (just `jwt~` with no disclosure)."""
    texts = [d.text if isinstance(d, Disclosure) else d for d in disclosures]
    return "~".join([jwt, *texts]) + "~"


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
    extra = dict(claims or {})
    if len(nested) + 1 > MAX_DISCLOSURES:
        raise ValueError(f"a token holds at most {MAX_DISCLOSURES} disclosures")
    if _DELEGATE_PAYLOAD in extra or _SD_ALG_CLAIM in extra:
        raise ValueError("claims may not replace delegate_payload or _sd_alg")
    content_disclosure = element_disclosure(dict(content))
    payload = {
        _DELEGATE_PAYLOAD: [element_placeholder(content_disclosure)],
        _SD_ALG_CLAIM: SD_ALG,
        **extra,
    }
    jwt = sign_jws(header, payload, key)
    return presentation(jwt, [content_disclosure, *nested])


def build_root(
    content: Mapping[str, Any],
    nested: Sequence[Disclosure],
    *,
    key: Mapping[str, object],
) -> str:
    """Build a root token: header `{"alg":"ES256","typ":"dc+sd-jwt","kid":<thumbprint>}`,
    no top-level claim besides `delegate_payload` and `_sd_alg`. Returns its
    presentation."""
    header = {"typ": TYP_ROOT, "kid": hashing.thumbprint(key)}
    return build_token(header=header, content=content, nested=nested, key=key)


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
    if not open_presentation.endswith("~"):
        raise ValueError("the open presentation must end in ~")
    claims = {"sd_hash": hashing.sd_hash(open_presentation), "iat": iat, "aud": aud, "nonce": nonce}
    return build_token(
        header={"typ": TYP_HOP}, content=content, nested=nested, key=key, claims=claims
    )


def join_chain(open_presentation: str, closed_presentation: str) -> str:
    """Return `open_presentation[:-1] + "~~" + closed_presentation` [M Mandates.cs:66-67].
    Raises ValueError when `open_presentation` does not end in `~`."""
    if not open_presentation.endswith("~"):
        raise ValueError("the open presentation must end in ~")
    return open_presentation[:-1] + CHAIN_JOIN + closed_presentation


def split_chain(chain: str) -> list[str]:
    """Split on `~~` and give every part but the last its `~` back, unless that part
    ends in a Key Binding JWT (then it is left as it is) [M SdJwt.cs:55-74]."""
    segments = chain.split(CHAIN_JOIN)
    for index, segment in enumerate(segments[:-1]):
        if segment.endswith("~"):
            continue
        tail = segment.rsplit("~", 1)[1] if "~" in segment else None
        if tail is None or tail.count(".") != 2:
            segments[index] = segment + "~"
    return segments


def issuer_jwt(text: str) -> str:
    """Return the text before the first `~` of a presentation or chain: the issuer JWT of
    its first token (check 3 hashes it)."""
    return text.split("~", 1)[0]


class _Resolver:
    """One pass of RFC 9901, section 7.1 over a payload."""

    def __init__(self, disclosures: Sequence[Disclosure]) -> None:
        self.by_digest: dict[str, Disclosure] = {}
        for disclosure in disclosures:
            digest = disclosure.digest
            if digest in self.by_digest:
                _fail(errors.RULE_TOKEN_DISCLOSURES, "a disclosure appears twice")
            self.by_digest[digest] = disclosure
        self.seen: set[str] = set()
        self.used: set[str] = set()

    def see(self, digest: object) -> Disclosure | None:
        if not isinstance(digest, str):
            _fail(errors.RULE_TOKEN_DISCLOSURES, "a digest is not a string")
        if digest in self.seen:
            _fail(errors.RULE_TOKEN_DISCLOSURES, "a digest appears twice in the token")
        self.seen.add(digest)
        disclosure = self.by_digest.get(digest)
        if disclosure is not None:
            self.used.add(digest)
        return disclosure

    def walk_value(self, value: Any, depth: int) -> Any:
        if depth > _MAX_DEPTH:
            _fail(errors.RULE_TOKEN_DISCLOSURES, "a token is nested too deeply")
        if isinstance(value, dict):
            return self.walk_object(value, depth + 1)
        if isinstance(value, list):
            return self.walk_array(value, depth + 1)
        return value

    def walk_object(self, obj: Mapping[str, Any], depth: int) -> JsonObject:
        result = {name: self.walk_value(v, depth) for name, v in obj.items() if name != _SD}
        if _SD not in obj:
            return result
        digests = obj[_SD]
        if not isinstance(digests, list):
            _fail(errors.RULE_TOKEN_DISCLOSURES, "an _sd claim is not an array")
        for digest in digests:
            disclosure = self.see(digest)
            if disclosure is None:
                continue
            if disclosure.name is None:
                _fail(errors.RULE_TOKEN_DISCLOSURES, "an array-element disclosure is in _sd")
            if disclosure.name in result:
                _fail(errors.RULE_TOKEN_DISCLOSURES, "a disclosure shadows an existing claim")
            result[disclosure.name] = self.walk_value(disclosure.value, depth)
        return result

    def walk_array(self, items: Sequence[Any], depth: int) -> list[Any]:
        result: list[Any] = []
        for item in items:
            if not _is_placeholder(item):
                result.append(self.walk_value(item, depth))
                continue
            disclosure = self.see(item[_PLACEHOLDER])
            if disclosure is None:
                continue
            if disclosure.name is not None:
                _fail(errors.RULE_TOKEN_DISCLOSURES, "an object-property disclosure is in an array")
            result.append(self.walk_value(disclosure.value, depth))
        return result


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
    if payload.get(_SD_ALG_CLAIM, SD_ALG) != SD_ALG:
        _fail(errors.RULE_TOKEN_DISCLOSURES, "the token's _sd_alg is not sha-256")
    resolver = _Resolver(disclosures)
    top = {name: value for name, value in payload.items() if name != _SD_ALG_CLAIM}
    result = resolver.walk_object(top, 0)
    if resolver.used != set(resolver.by_digest):
        _fail(errors.RULE_TOKEN_DISCLOSURES, "a disclosure is not referenced by the token")
    return result
