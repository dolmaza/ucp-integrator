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

from collections.abc import Collection, Mapping
from dataclasses import dataclass
from typing import Final, Literal, overload

from ap2_mandates import hashing
from ap2_mandates.mandates import (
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

type Kind = Literal["checkout", "payment"]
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
    raise NotImplementedError("T07")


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
    raise NotImplementedError("T07")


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
    raise NotImplementedError("T07")
