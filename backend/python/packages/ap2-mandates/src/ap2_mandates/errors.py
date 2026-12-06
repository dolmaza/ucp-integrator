"""The package's one exception and its frozen lists of codes and rules.

The codes are the gateway's own AP2 and request-signature codes. A new code or rule
is added by the orchestrating session only, together with `CONTRACTS.md`.
"""

from typing import Final

# Codes the package raises.
MANDATE_INVALID_SIGNATURE: Final = "mandate_invalid_signature"
MANDATE_EXPIRED: Final = "mandate_expired"
MANDATE_SCOPE_MISMATCH: Final = "mandate_scope_mismatch"
AGENT_MISSING_KEY: Final = "agent_missing_key"
MERCHANT_AUTHORIZATION_INVALID: Final = "merchant_authorization_invalid"
DIGEST_MISMATCH: Final = "digest_mismatch"
SIGNATURE_MISSING: Final = "signature_missing"
SIGNATURE_INVALID: Final = "signature_invalid"
KEY_NOT_FOUND: Final = "key_not_found"

CODES: Final = frozenset(
    {
        MANDATE_INVALID_SIGNATURE,
        MANDATE_EXPIRED,
        MANDATE_SCOPE_MISMATCH,
        AGENT_MISSING_KEY,
        MERCHANT_AUTHORIZATION_INVALID,
        DIGEST_MISMATCH,
        SIGNATURE_MISSING,
        SIGNATURE_INVALID,
        KEY_NOT_FOUND,
    }
)

# Rules the package sets. `claim.<name>` is built with `claim_rule`.
RULE_CHAIN_SIZE: Final = "chain.size"
RULE_CHAIN_TOKENS: Final = "chain.tokens"
RULE_CHAIN_UNCLOSED: Final = "chain.unclosed"
RULE_CHAIN_KEY_BINDING: Final = "chain.key_binding"
RULE_TOKEN_FORMAT: Final = "token.format"
RULE_TOKEN_ALG: Final = "token.alg"
RULE_TOKEN_DISCLOSURES: Final = "token.disclosures"
RULE_TOKEN_DELEGATE_PAYLOAD: Final = "token.delegate_payload"
RULE_ROOT_KID: Final = "root.kid"
RULE_ROOT_TYP: Final = "root.typ"
RULE_ROOT_SIGNATURE: Final = "root.signature"
RULE_CNF: Final = "cnf"
RULE_HOP_TYP: Final = "hop.typ"
RULE_HOP_SIGNATURE: Final = "hop.signature"
RULE_HOP_SD_HASH: Final = "hop.sd_hash"
RULE_HOP_AUD: Final = "hop.aud"
RULE_HOP_NONCE: Final = "hop.nonce"
RULE_TIME_EXP: Final = "time.exp"
RULE_TIME_IAT: Final = "time.iat"
RULE_VCT: Final = "vct"
RULE_CHECKOUT_HASH: Final = "checkout_hash"
RULE_MANDATE_DISCLOSURES: Final = "mandate.disclosures"
RULE_SIGNATURE_CREATED: Final = "signature.created"
RULE_SIGNATURE_MULTIPLE: Final = "signature.multiple"
RULE_SIGNATURE_COMPONENTS: Final = "signature.components"
# Added by T06 (second slice).
RULE_TOKEN_HEADER: Final = "token.header"
RULE_CONTENT: Final = "content"
RULE_CHECKOUT_KID: Final = "checkout.kid"
RULE_CHECKOUT_SIGNATURE: Final = "checkout.signature"


def claim_rule(name: str) -> str:
    """Return the rule for an open claim that changed in the closed content."""
    return f"claim.{name}"


class Ap2Error(Exception):
    """A refusal by this package. It never carries token text."""

    def __init__(
        self,
        code: str,
        rule: str | None = None,
        message: str = "",
        *,
        expected: str | None = None,
        received: str | None = None,
    ) -> None:
        if code not in CODES:
            raise ValueError(f"unknown error code: {code}")
        super().__init__(message or code)
        self.code = code
        self.rule = rule
        self.message = message or code
        self.expected = expected
        self.received = received
