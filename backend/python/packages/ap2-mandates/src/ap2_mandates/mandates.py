"""The four mandate kinds: content models, issuing (consent key) and closing (agent key).

Format: part 04, sections 2.2 to 2.8. Every function returns presentation strings
(`jwt~d1~...~`) or chains (`open[:-1] + "~~" + closed`), never re-serialised JSON.

Issuing writes one array-element disclosure per `allowed[]` and per
`acceptable_items[]` entry [N14(4), N15(d)]; every other claim is in clear inside the
one disclosed `delegate_payload` content. Roots carry no `iss`: the verifier knows a
layer-issued root by its header `kid` (`verify_chain(own_root_kids=...)`) [D4 rows 5-8].

Bodies are filled by task T07; signatures are frozen by T06.
"""

from collections.abc import Mapping, Sequence
from dataclasses import dataclass
from typing import Final, Literal

from pydantic import BaseModel, ConfigDict

from ap2_mandates import hashing, sdjwt
from ap2_mandates.constraints import (
    CheckoutConstraint,
    Payee,
    PaymentAmount,
    PaymentConstraint,
    PaymentInstrument,
    Pisp,
)

VCT_OPEN_CHECKOUT: Final = "mandate.checkout.open.1"
VCT_CHECKOUT: Final = "mandate.checkout.1"
VCT_OPEN_PAYMENT: Final = "mandate.payment.open.1"
VCT_PAYMENT: Final = "mandate.payment.1"

# Claims an open content may hold without repeating them in the closed content (2.5).
OPEN_ONLY_CLAIMS: Final = frozenset({"vct", "constraints", "cnf", "iat", "exp"})

CLOSED_TTL_SECONDS: Final = 600
"""Closed mandates expire 10 minutes after `iat` [M MandateIssuer.cs:70]."""
APPROVAL_TTL_SECONDS: Final = 600
"""The approval token expires 10 minutes after it is signed [D4 row 2]."""
DAY_SECONDS: Final = 86_400
VALID_DAYS_MIN: Final = 1
VALID_DAYS_MAX: Final = 30


class _Content(BaseModel):
    """A resolved mandate content. Unknown claims are kept (`extra="allow"`), because an
    open claim outside `OPEN_ONLY_CLAIMS` must reappear unchanged in the closed content
    (V17)."""

    model_config = ConfigDict(strict=True, frozen=True, extra="allow")

    iat: int
    exp: int


class Cnf(BaseModel):
    """`cnf` of an open content: the agent's public JWK [M CheckoutMandateVerifier.cs:117]."""

    model_config = ConfigDict(strict=True, frozen=True, extra="ignore")

    jwk: dict[str, str]


class OpenMandateContent(_Content):
    """Base of the two open contents."""

    cnf: Cnf


class ClosedMandateContent(_Content):
    """Base of the two closed contents."""


class OpenCheckoutContent(OpenMandateContent):
    """Open checkout content (root, consent key)."""

    vct: Literal["mandate.checkout.open.1"] = VCT_OPEN_CHECKOUT
    constraints: list[CheckoutConstraint]


class OpenPaymentContent(OpenMandateContent):
    """Open payment content (root, consent key). Until stage 3 the layer issues only
    `amount_range`, `budget` (when `budget_max` is set), `allowed_payees` and
    `reference`."""

    vct: Literal["mandate.payment.open.1"] = VCT_OPEN_PAYMENT
    constraints: list[PaymentConstraint]


class ClosedCheckoutContent(ClosedMandateContent):
    """Closed checkout content (hop, agent key). `checkout_jwt` is the value revealed by
    the object-property disclosure `[salt, "checkout_jwt", <attached JWS>]` whose digest
    sits in the content's `_sd` [N11a]; a content with `checkout_jwt` in clear parses the
    same way."""

    vct: Literal["mandate.checkout.1"] = VCT_CHECKOUT
    checkout_jwt: str
    checkout_hash: str


class ClosedPaymentContent(ClosedMandateContent):
    """Closed payment content (hop, agent key), and the approval content (root, consent
    key). `transaction_id` is the checkout hash; amounts are integer minor units."""

    vct: Literal["mandate.payment.1"] = VCT_PAYMENT
    transaction_id: str
    payee: Payee
    payment_amount: PaymentAmount
    payment_instrument: PaymentInstrument
    execution_date: str | None = None
    pisp: Pisp | None = None


type OpenContent = OpenCheckoutContent | OpenPaymentContent
type ClosedContent = ClosedCheckoutContent | ClosedPaymentContent


@dataclass(frozen=True, slots=True)
class IssuedOpenPair:
    """The two open mandates the layer signs when the user confirms limits.

    `open_checkout` and `open_payment` are presentation strings with every disclosure,
    trailing `~` included. `iat` and `exp` are the contents' times (the set's `exp`).
    """

    open_checkout: str
    open_payment: str
    iat: int
    exp: int

    @property
    def open_checkout_digest(self) -> str:
        """Hash of the open checkout presentation as issued: `conditional_transaction_id`
        and the column `mandate_sets.open_checkout_digest` [N14(4)]."""
        return hashing.sd_hash(self.open_checkout)

    @property
    def open_payment_jwt_digest(self) -> str:
        """Hash of the open payment issuer JWT (text before the first `~`): the column
        `mandate_sets.open_payment_jwt_digest`, looked up by check 3 [N15(a)]."""
        return hashing.sd_hash(sdjwt.issuer_jwt(self.open_payment))


def issue_open_checkout(
    constraints: Sequence[CheckoutConstraint],
    *,
    agent_jwk: Mapping[str, object],
    consent_key: Mapping[str, object],
    iat: int,
    exp: int,
) -> str:
    """Sign an open checkout mandate as a root token and return its presentation
    `R~Dc~D1~...~` (layout 2.8).

    Header `{"alg":"ES256","typ":"dc+sd-jwt","kid":<consent kid>}`; payload
    `{"delegate_payload":[{"...":<digest of Dc>}],"_sd_alg":"sha-256"}`;
    content `{"vct","constraints","cnf":{"jwk":<public agent_jwk>},"iat","exp"}` with one
    array-element disclosure per `allowed[]` and `acceptable_items[]` entry.
    `agent_jwk` is reduced to its public members. Raises ValueError for an
    `UnknownConstraint`, a private `agent_jwk`, a public `consent_key`, or `exp <= iat`.
    """
    raise NotImplementedError("T07")


def issue_open_payment(
    constraints: Sequence[PaymentConstraint],
    *,
    agent_jwk: Mapping[str, object],
    consent_key: Mapping[str, object],
    iat: int,
    exp: int,
) -> str:
    """Sign an open payment mandate as a root token and return its presentation.

    As `issue_open_checkout`, with `vct` `mandate.payment.open.1`; one array-element
    disclosure per `allowed[]` entry of `allowed_payees` (and of the stage-3 `allowed`
    lists). Raises ValueError as `issue_open_checkout` does.
    """
    raise NotImplementedError("T07")


def issue_open_pair(
    *,
    checkout_constraints: Sequence[CheckoutConstraint],
    payment_constraints: Sequence[PaymentConstraint],
    agent_jwk: Mapping[str, object],
    consent_key: Mapping[str, object],
    now: int,
    valid_days: int,
) -> IssuedOpenPair:
    """Issue the open checkout, then the open payment mandate, both with `iat = now` and
    `exp = now + valid_days * DAY_SECONDS`. Appends
    `Reference(conditional_transaction_id=<hash of the open checkout presentation>)`
    to `payment_constraints` (which must not already hold one).

    Used by `services/limits.py` when the user says Yes. Raises ValueError when
    `valid_days` is outside 1 to 30, and as `issue_open_checkout` does.
    """
    raise NotImplementedError("T07")


def close_checkout(
    open_checkout: str,
    *,
    agent_key: Mapping[str, object],
    checkout_jwt: str,
    aud: str,
    now: int,
    nonce: str | None = None,
) -> str:
    """Close an open checkout mandate and return the chain `R~Dc~...~~H~Dcl~Dcj~`.

    `open_checkout` is the open presentation as the agent wants to present it (it may
    leave out nested disclosures). The hop: header `{"alg":"ES256","typ":"kb+sd-jwt"}`,
    claims `sd_hash` (hash of `open_checkout`), `iat = now`, `aud` (the gateway's public
    base URL), `nonce` (default `sdjwt.new_nonce()`); content `{"vct":"mandate.checkout.1",
    "_sd":[<digest of Dcj>],"checkout_hash":<hash of checkout_jwt>,"iat":now,
    "exp":now+600}` with `Dcj = [salt, "checkout_jwt", checkout_jwt]`.
    Raises ValueError when `open_checkout` does not end in `~` or `agent_key` is public.
    """
    raise NotImplementedError("T07")


def close_payment(
    open_payment: str,
    *,
    agent_key: Mapping[str, object],
    transaction_id: str,
    payee: Payee,
    payment_amount: PaymentAmount,
    payment_instrument: PaymentInstrument,
    aud: str,
    now: int,
    execution_date: str | None = None,
    pisp: Pisp | None = None,
) -> str:
    """Close an open payment mandate and return the chain `R~Dc~...~~H~Dcl~`: the body
    field `payment_mandate` of `POST /agent/v1/payment-requests`.

    Hop claims: `sd_hash` (hash of `open_payment`), `iat = now`, `aud` (= `issuer` from
    the proposal answer, i.e. `AP2_ISSUER`), `nonce = transaction_id`. Content: a
    `ClosedPaymentContent` with `iat = now`, `exp = now + CLOSED_TTL_SECONDS`; absent
    optional fields are left out. Raises ValueError as `close_checkout` does.
    """
    raise NotImplementedError("T07")


def issue_approval(
    *,
    consent_key: Mapping[str, object],
    transaction_id: str,
    payee: Payee,
    payment_amount: PaymentAmount,
    payment_instrument: PaymentInstrument,
    now: int,
    execution_date: str | None = None,
    pisp: Pisp | None = None,
) -> str:
    """Sign the approval mandate (user-present form) and return `R~Dcl~`.

    A single root token with the open header (`typ` `dc+sd-jwt`, consent `kid`), top-level
    no `iss` and no binding claims, whose one content is a `ClosedPaymentContent` with
    `iat = now` and `exp = now + APPROVAL_TTL_SECONDS` [part 02, 9.1 step 3]. Used by
    `services/approvals.py`; the result goes into `payment_requests.approval_mandate`.
    """
    raise NotImplementedError("T07")
