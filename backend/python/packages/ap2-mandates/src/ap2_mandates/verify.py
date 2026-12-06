"""The mandate chain verifier (part 04, section 5).

Two steps, so the layer can run its own checks 3 and 4 between them, in the order of
part 02, section 9:
- `verify_root` runs V1 to V7 (layer rows 1 and 2);
- `verify_rest` runs V8 to V18 (layer rows 5, 6 and 7).
`verify_chain` runs both. The first failure raises `Ap2Error`; no error carries token text.

Codes and rules (rule constants in `ap2_mandates.errors`); `invalid` =
`mandate_invalid_signature`, `scope` = `mandate_scope_mismatch`:

| # | Check | Code | Rule |
|---|---|---|---|
| V1 | chain at most 64 KiB | invalid | chain.size |
| V1 | split on `~~` gives 1 or 2 tokens | invalid | chain.tokens |
| V2 | each token a compact JWS, `alg` ES256 | invalid | token.format, token.alg |
| V2 | no header `jwk` | invalid | token.header |
| V3 | at most 64 disclosures per token | invalid | mandate.disclosures |
| V3 | disclosures resolve (RFC 9901), `_sd_alg` sha-256 | invalid | token.disclosures |
| V3 | exactly one disclosed `delegate_payload` element | invalid | token.delegate_payload |
| V4 | no trailing Key Binding JWT [P0(4); D4 row 10] | invalid | chain.key_binding |
| V5 | root header `kid` is a key of `root_keys` | agent_missing_key | root.kid |
| V6 | root `typ` `dc+sd-jwt` when the root `kid` is in `own_root_kids` | invalid | root.typ |
| V7 | root signature | invalid | root.signature |
| V8 | hop `typ` `kb+sd-jwt` or `kb-sd-jwt` [D4 row 1] | invalid | hop.typ |
| V9 | hop signed by the root content's `cnf.jwk` | invalid | hop.signature |
| V10 | hop `sd_hash` = hash of the open presentation | invalid | hop.sd_hash |
| V11 | open content has `cnf.jwk`; closed content and hop top level have no `cnf` | invalid | cnf |
| V12 | hop `aud` present, equal to `expected_aud` if given | invalid | hop.aud |
| V13 | hop `nonce` present, equal to `expected_nonce` if given | invalid | hop.nonce |
| V14 | the last token holds a closed content | invalid | chain.unclosed |
| V15 | `exp`/`iat` integers on every content, 300 s skew | mandate_expired | time.exp, time.iat |
| V16 | `vct` values match `kind` | scope | vct |
| V16 | each content parses as its model | scope | content |
| V17 | open claims outside `OPEN_ONLY_CLAIMS` unchanged | scope | claim.<name> |
| V18 | checkout: `checkout_hash` = hash of `checkout_jwt` | scope | checkout_hash |

V8 to V13 apply only to a two-token chain. `expected_*=None` skips only the
comparison, never the presence check [N15(c)]. On `hop.aud` and `hop.nonce` the error
carries `expected` and `received`.

Bodies are filled by task T07; signatures are frozen by T06.
"""

import json
from collections.abc import Collection, Mapping
from dataclasses import dataclass
from typing import Any, Final, Literal, NoReturn, TypeIs, overload

from pydantic import BaseModel, ValidationError

from ap2_mandates import errors, hashing, sdjwt
from ap2_mandates.mandates import (
    OPEN_ONLY_CLAIMS,
    VCT_CHECKOUT,
    VCT_OPEN_CHECKOUT,
    VCT_OPEN_PAYMENT,
    VCT_PAYMENT,
    ClosedCheckoutContent,
    ClosedMandateContent,
    ClosedPaymentContent,
    OpenCheckoutContent,
    OpenMandateContent,
    OpenPaymentContent,
)
from ap2_mandates.sdjwt import JsonObject, SdJwt

MAX_CHAIN_BYTES: Final = 64 * 1024
MAX_TOKENS: Final = 2
SKEW_SECONDS: Final = 300

_SCOPE: Final = errors.MANDATE_SCOPE_MISMATCH
_OPEN_VCTS: Final = frozenset({VCT_OPEN_CHECKOUT, VCT_OPEN_PAYMENT})

type Kind = Literal["checkout", "payment"]

_VCTS: Final[Mapping[str, tuple[str, str]]] = {
    "checkout": (VCT_OPEN_CHECKOUT, VCT_CHECKOUT),
    "payment": (VCT_OPEN_PAYMENT, VCT_PAYMENT),
}
type RootKeys = Mapping[str, Mapping[str, object]]
"""Public JWKs of accepted root signers, by `kid` (RFC 7638 thumbprint) [D4 rows 5-8]."""


@dataclass(frozen=True, slots=True)
class VerifiedRoot[O: OpenMandateContent, C: ClosedMandateContent]:
    """A chain whose structure and root passed V1 to V7 (layer rows 1 and 2).

    `root_jwt` is the issuer JWT of the first token; `agent_jwk` is the root content's
    `cnf.jwk` as found (None on a one-token chain or when absent), for the layer's key tie
    (row 4). `tokens` and `contents` are the parsed tokens and their resolved contents;
    `open_model` and `closed_model` are the content models of `kind`.
    """

    kind: Kind
    root_kid: str
    root_jwt: str
    agent_jwk: Mapping[str, object] | None
    tokens: tuple[SdJwt, ...]
    contents: tuple[JsonObject, ...]
    open_model: type[O]
    closed_model: type[C]

    @property
    def root_jwt_digest(self) -> str:
        """Hash of `root_jwt`: compared with `mandate_sets.open_payment_jwt_digest` (row 3)."""
        return hashing.sd_hash(self.root_jwt)

    @property
    def agent_kid(self) -> str | None:
        """RFC 7638 thumbprint of `agent_jwk`, or None when it is absent or not a P-256
        JWK; compared with the request's `keyid` (row 4)."""
        if self.agent_jwk is None:
            return None
        try:
            return hashing.thumbprint(self.agent_jwk)
        except (ValueError, KeyError):
            return None


@dataclass(frozen=True, slots=True)
class VerifiedChain[O: OpenMandateContent, C: ClosedMandateContent]:
    """A chain that passed V1 to V18.

    - `open_content`, `open_presentation`, `agent_jwk`, `hop_aud`, `hop_nonce`: None on a
      one-token chain (the approval form and the .NET "valid single token" case).
    - `open_presentation`: the first token as presented, trailing `~` included.
    - `final_presentation`: the last token as presented (`H~Dcl~`, or `R~Dcl~`).
    - contents are resolved: undisclosed `allowed[]` entries are absent [R8(j)].
    """

    kind: Kind
    root_kid: str
    root_jwt: str
    open_content: O | None
    closed_content: C
    agent_jwk: dict[str, str] | None
    open_presentation: str | None
    final_presentation: str
    hop_aud: str | None
    hop_nonce: str | None

    @property
    def root_jwt_digest(self) -> str:
        """Hash of `root_jwt` (row 3)."""
        return hashing.sd_hash(self.root_jwt)

    @property
    def reference(self) -> str:
        """Receipt `reference`: hash of `final_presentation` [N14(2)]."""
        return hashing.sd_hash(self.final_presentation)

    @property
    def agent_kid(self) -> str | None:
        """RFC 7638 thumbprint of `agent_jwk`, or None on a one-token chain."""
        return None if self.agent_jwk is None else hashing.thumbprint(self.agent_jwk)


type PaymentRoot = VerifiedRoot[OpenPaymentContent, ClosedPaymentContent]
type CheckoutRoot = VerifiedRoot[OpenCheckoutContent, ClosedCheckoutContent]
type PaymentChain = VerifiedChain[OpenPaymentContent, ClosedPaymentContent]
type CheckoutChain = VerifiedChain[OpenCheckoutContent, ClosedCheckoutContent]


@overload
def verify_root(
    chain: str,
    *,
    root_keys: RootKeys,
    own_root_kids: Collection[str] = (),
    kind: Literal["payment"],
) -> PaymentRoot: ...
@overload
def verify_root(
    chain: str,
    *,
    root_keys: RootKeys,
    own_root_kids: Collection[str] = (),
    kind: Literal["checkout"],
) -> CheckoutRoot: ...
def verify_root(
    chain: str, *, root_keys: RootKeys, own_root_kids: Collection[str] = (), kind: Kind
) -> PaymentRoot | CheckoutRoot:
    """Run V1 to V7 on `chain` (layer rows 1 and 2) and return the parsed root.

    `own_root_kids` holds the `kid`s of the layer's own consent keys; a root whose header
    `kid` is in it must have `typ` `dc+sd-jwt` (V6); empty skips V6 for every root.
    A trailing Key Binding JWT is refused on a two-token chain (P0(4)) and, as a limit
    of this verifier rather than a rule of the specification, on a one-token chain too
    [D4 row 10]. Raises `Ap2Error`.
    """
    if len(chain.encode("utf-8")) > MAX_CHAIN_BYTES:
        _fail(errors.RULE_CHAIN_SIZE, f"a mandate chain is larger than {MAX_CHAIN_BYTES} bytes")
    if not chain.isascii():
        _fail(errors.RULE_TOKEN_FORMAT, "a mandate chain holds a character outside ASCII")
    texts = sdjwt.split_chain(chain)
    if len(texts) > MAX_TOKENS:
        _fail(errors.RULE_CHAIN_TOKENS, f"a mandate chain has at most {MAX_TOKENS} tokens")
    # V2 and the disclosure count of V3, then resolution and the one content (V3).
    tokens = tuple(sdjwt.parse(text) for text in texts)
    contents = tuple(token.content() for token in tokens)
    # V4 [P0(4); D4 row 10].
    if any(token.key_binding is not None for token in tokens):
        _fail(errors.RULE_CHAIN_KEY_BINDING, "a mandate chain may not carry a Key Binding JWT")
    root = tokens[0]
    kid = root.jws.header.get("kid")
    if not isinstance(kid, str) or kid not in root_keys:
        _fail(
            errors.RULE_ROOT_KID,
            "the root mandate names no known signing key",
            errors.AGENT_MISSING_KEY,
        )
    if kid in own_root_kids and root.jws.header.get("typ") != sdjwt.TYP_ROOT:
        _fail(errors.RULE_ROOT_TYP, f"a root mandate of this layer must have typ {sdjwt.TYP_ROOT}")
    if not sdjwt.signature_valid(root.issuer_jwt, root_keys[kid]):
        _fail(errors.RULE_ROOT_SIGNATURE, "the root mandate signature does not verify")
    agent_jwk = _cnf_jwk(contents[0]) if len(tokens) == MAX_TOKENS else None
    if kind == "payment":
        return VerifiedRoot[OpenPaymentContent, ClosedPaymentContent](
            kind=kind,
            root_kid=kid,
            root_jwt=root.issuer_jwt,
            agent_jwk=agent_jwk,
            tokens=tokens,
            contents=contents,
            open_model=OpenPaymentContent,
            closed_model=ClosedPaymentContent,
        )
    return VerifiedRoot[OpenCheckoutContent, ClosedCheckoutContent](
        kind=kind,
        root_kid=kid,
        root_jwt=root.issuer_jwt,
        agent_jwk=agent_jwk,
        tokens=tokens,
        contents=contents,
        open_model=OpenCheckoutContent,
        closed_model=ClosedCheckoutContent,
    )


def verify_rest[O: OpenMandateContent, C: ClosedMandateContent](
    root: VerifiedRoot[O, C],
    *,
    expected_aud: str | None,
    expected_nonce: str | None,
    now: int,
) -> VerifiedChain[O, C]:
    """Run V8 to V18 (layer rows 5, 6 and 7) on a chain that passed `verify_root`.

    For `kind="payment"` the layer passes `expected_aud=AP2_ISSUER` and
    `expected_nonce` = the `transaction_id` it computed from the request's checkout JWT
    [D4 rows 5-8]. Raises `Ap2Error`.
    """
    tokens, contents = root.tokens, root.contents
    open_vct, closed_vct = _VCTS[root.kind]
    hop_aud: str | None = None
    hop_nonce: str | None = None
    open_presentation: str | None = None
    if len(tokens) == MAX_TOKENS:
        open_presentation = tokens[0].presentation
        hop_aud, hop_nonce = _check_hop(
            root,
            open_presentation,
            expected_aud=expected_aud,
            expected_nonce=expected_nonce,
        )
    # V14: the chain ends in a closed content.
    if contents[-1].get("vct") in _OPEN_VCTS:
        _fail(errors.RULE_CHAIN_UNCLOSED, "the mandate chain ends in an open mandate")
    # V15: times on every content, and the hop's own iat.
    for content in contents:
        _check_time(content, now)
    if len(tokens) == MAX_TOKENS:
        _check_iat(tokens[1].jws.payload.get("iat"), now)
    # V16: vct values, then the content models.
    if contents[-1].get("vct") != closed_vct or (
        len(contents) == MAX_TOKENS and contents[0].get("vct") != open_vct
    ):
        _fail(errors.RULE_VCT, "a mandate vct does not match the chain kind", _SCOPE)
    closed_content = _parse(root.closed_model, contents[-1])
    open_content: Any = None
    agent_jwk: dict[str, str] | None = None
    if len(contents) == MAX_TOKENS:
        open_content = _parse(root.open_model, contents[0])
        agent_jwk = dict(open_content.cnf.jwk)
        # V17: open claims outside OPEN_ONLY_CLAIMS reappear unchanged.
        for name, value in contents[0].items():
            if name in OPEN_ONLY_CLAIMS:
                continue
            if name not in contents[1] or _canonical(contents[1][name]) != _canonical(value):
                _fail(
                    errors.claim_rule(name),
                    "an open mandate claim changed in the closed mandate",
                    _SCOPE,
                )
    # V18: checkout_hash is the hash of the disclosed checkout_jwt.
    if isinstance(closed_content, ClosedCheckoutContent):
        checkout_jwt = closed_content.checkout_jwt
        if not checkout_jwt.isascii() or (
            hashing.sd_hash(checkout_jwt) != closed_content.checkout_hash
        ):
            _fail(
                errors.RULE_CHECKOUT_HASH,
                "checkout_hash is not the hash of the mandate's checkout_jwt",
                _SCOPE,
            )
    return VerifiedChain(
        kind=root.kind,
        root_kid=root.root_kid,
        root_jwt=root.root_jwt,
        open_content=open_content,
        closed_content=closed_content,
        agent_jwk=agent_jwk,
        open_presentation=open_presentation,
        final_presentation=tokens[-1].presentation,
        hop_aud=hop_aud,
        hop_nonce=hop_nonce,
    )


@overload
def verify_chain(
    chain: str,
    *,
    root_keys: RootKeys,
    own_root_kids: Collection[str] = (),
    kind: Literal["payment"],
    expected_aud: str | None,
    expected_nonce: str | None,
    now: int,
) -> PaymentChain: ...
@overload
def verify_chain(
    chain: str,
    *,
    root_keys: RootKeys,
    own_root_kids: Collection[str] = (),
    kind: Literal["checkout"],
    expected_aud: str | None,
    expected_nonce: str | None,
    now: int,
) -> CheckoutChain: ...
def verify_chain(
    chain: str,
    *,
    root_keys: RootKeys,
    own_root_kids: Collection[str] = (),
    kind: Kind,
    expected_aud: str | None,
    expected_nonce: str | None,
    now: int,
) -> PaymentChain | CheckoutChain:
    """Verify a one- or two-token chain: `verify_root` then `verify_rest` [N11(c)].

    Checkout chains: `kind="checkout"`, `expected_aud` = the gateway's public base URL.
    Raises `Ap2Error`.
    """
    if kind == "payment":
        payment_root = verify_root(
            chain, root_keys=root_keys, own_root_kids=own_root_kids, kind="payment"
        )
        return verify_rest(
            payment_root, expected_aud=expected_aud, expected_nonce=expected_nonce, now=now
        )
    checkout_root = verify_root(
        chain, root_keys=root_keys, own_root_kids=own_root_kids, kind="checkout"
    )
    return verify_rest(
        checkout_root, expected_aud=expected_aud, expected_nonce=expected_nonce, now=now
    )


def _fail(rule: str, message: str, code: str = errors.MANDATE_INVALID_SIGNATURE) -> NoReturn:
    raise errors.Ap2Error(code, rule, message)


def _cnf_jwk(content: Mapping[str, Any]) -> Mapping[str, object] | None:
    cnf = content.get("cnf")
    jwk = cnf.get("jwk") if isinstance(cnf, dict) else None
    return jwk if isinstance(jwk, dict) else None


def _check_hop(
    root: VerifiedRoot[Any, Any],
    open_presentation: str,
    *,
    expected_aud: str | None,
    expected_nonce: str | None,
) -> tuple[str, str]:
    """V8 to V13 on the closing hop; return its `aud` and `nonce`."""
    hop = root.tokens[1]
    claims = hop.jws.payload
    if hop.jws.header.get("typ") not in sdjwt.HOP_TYPES:
        _fail(errors.RULE_HOP_TYP, "the closing mandate does not carry a key-binding hop typ")
    if root.agent_jwk is None:
        _fail(errors.RULE_CNF, "the open mandate confirms no agent key in cnf.jwk")
    if not sdjwt.signature_valid(hop.issuer_jwt, root.agent_jwk):
        _fail(errors.RULE_HOP_SIGNATURE, "the closing mandate is not signed by the confirmed key")
    if claims.get("sd_hash") != hashing.sd_hash(open_presentation):
        _fail(errors.RULE_HOP_SD_HASH, "the closing mandate is not bound to the open mandate")
    if "cnf" in claims or "cnf" in root.contents[1]:
        _fail(errors.RULE_CNF, "a closing mandate may not carry cnf")
    aud = _binding(claims, "aud", expected_aud, errors.RULE_HOP_AUD)
    nonce = _binding(claims, "nonce", expected_nonce, errors.RULE_HOP_NONCE)
    return aud, nonce


def _binding(claims: Mapping[str, Any], name: str, expected: str | None, rule: str) -> str:
    """V12 and V13: the claim is a non-empty string, equal to `expected` when given."""
    value = claims.get(name)
    if not isinstance(value, str) or not value:
        raise errors.Ap2Error(
            errors.MANDATE_INVALID_SIGNATURE,
            rule,
            f"the closing mandate carries no {name}",
            expected=expected,
        )
    if expected is not None and value != expected:
        raise errors.Ap2Error(
            errors.MANDATE_INVALID_SIGNATURE,
            rule,
            f"the closing mandate {name} is not the expected value",
            expected=expected,
            received=value,
        )
    return value


def _is_int(value: object) -> TypeIs[int]:
    return isinstance(value, int) and not isinstance(value, bool)


def _check_time(content: Mapping[str, Any], now: int) -> None:
    """V15 on one content: integer `exp` not past (with skew), then `iat`."""
    exp = content.get("exp")
    if not _is_int(exp):
        _fail(errors.RULE_TIME_EXP, "a mandate carries no integer exp", errors.MANDATE_EXPIRED)
    if now > exp + SKEW_SECONDS:
        _fail(errors.RULE_TIME_EXP, "a mandate has expired", errors.MANDATE_EXPIRED)
    _check_iat(content.get("iat"), now)


def _check_iat(iat: object, now: int) -> None:
    if not _is_int(iat):
        _fail(errors.RULE_TIME_IAT, "a mandate carries no integer iat", errors.MANDATE_EXPIRED)
    if iat > now + SKEW_SECONDS:
        _fail(errors.RULE_TIME_IAT, "a mandate is issued in the future", errors.MANDATE_EXPIRED)


def _parse[M: BaseModel](model: type[M], content: Mapping[str, Any]) -> M:
    """V16: parse a content as its model; the pydantic error (which quotes input) is
    dropped, so no token text reaches the `Ap2Error`."""
    parsed: M | None = None
    try:
        parsed = model.model_validate(content)
    except ValidationError:
        pass
    if parsed is None:
        _fail(errors.RULE_CONTENT, "a mandate content does not match its kind", _SCOPE)
    return parsed


def _canonical(value: object) -> str:
    """Compare JSON values strictly (`true` is not `1`, `1.0` is not `1`)."""
    return json.dumps(value, sort_keys=True, separators=(",", ":"), ensure_ascii=False)
