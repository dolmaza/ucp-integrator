"""The .NET fixtures of T07a through our verifier (part 04, section 7; D4 row 13).

Each case gets the verdict the specification requires. Where that differs from the
verdict the .NET verifier recorded (`fixtures/dotnet/DIFFERENCES.md`), the test asserts
our verdict and its id names the difference; no `xfail`.
"""

import json
from dataclasses import dataclass
from pathlib import Path
from typing import Any

import pytest

from ap2_mandates import errors, hashing, keys, mandates, sdjwt, verify
from ap2_mandates.constraints import AllowedMerchants, Merchant
from ap2_mandates.errors import Ap2Error

FIXTURES = Path(__file__).parent / "fixtures" / "dotnet"
NOW = 1767225700
INVALID = errors.MANDATE_INVALID_SIGNATURE
SCOPE = errors.MANDATE_SCOPE_MISMATCH


def _load(name: str) -> Any:
    return json.loads((FIXTURES / name).read_text(encoding="utf-8"))


@dataclass(frozen=True)
class Expected:
    """Our verdict: accepted (code None) or refused with `code` and `rule`. `difference`
    names the DIFFERENCES.md item when the .NET verdict is not ours."""

    code: str | None = None
    rule: str | None = None
    difference: str | None = None


EXPECTED: dict[str, Expected] = {
    # mandates.json
    "open_checkout": Expected(INVALID, "chain.unclosed", "diff2-unclosed-code-invalid-not-scope"),
    "single_closed_nested": Expected(),
    "chain_nested_sd_hash": Expected(),
    "chain_nested_issuer_jwt_hash": Expected(
        INVALID, "hop.sd_hash", "diff1-issuer-jwt-hash-binding-refused"
    ),
    "single_closed_clear": Expected(),  # diff5: checkout_jwt in clear, same verdict
    "chain_clear": Expected(errors.MANDATE_EXPIRED, "time.iat", "diff4-open-without-iat-refused"),
    # negatives.json
    "root_kid_not_published": Expected(errors.AGENT_MISSING_KEY, "root.kid"),
    "root_signed_by_other_key_same_kid": Expected(INVALID, "root.signature"),
    "hop_signed_by_other_key": Expected(INVALID, "hop.signature"),
    "hop_bound_to_other_mandate": Expected(INVALID, "hop.sd_hash"),
    "intermediate_type_at_end": Expected(INVALID, "hop.typ"),
    "checkout_hash_mismatch": Expected(SCOPE, "checkout_hash", "diff3-checkout-hash-code-scope"),
    "open_left_unclosed": Expected(
        INVALID, "chain.unclosed", "diff2-unclosed-code-invalid-not-scope"
    ),
    "tampered_disclosure": Expected(INVALID, "token.disclosures"),
    "chain_too_long": Expected(INVALID, "chain.tokens"),
}

CASES = [case for name in ("mandates.json", "negatives.json") for case in _load(name)["cases"]]


def _id(case: dict[str, Any]) -> str:
    difference = EXPECTED[case["name"]].difference
    return case["name"] if difference is None else f"{case['name']}-{difference}"


def test_every_fixture_case_has_an_expected_verdict() -> None:
    assert sorted(EXPECTED) == sorted(case["name"] for case in CASES)


@pytest.mark.parametrize("case", CASES, ids=_id)
def test_dotnet_case_gets_the_specified_verdict(case: dict[str, Any]) -> None:
    expected = EXPECTED[case["name"]]
    recorded = case["dotnet_verdict"]
    if expected.difference is None:
        # No difference: our verdict is the recorded .NET verdict.
        assert recorded["accepted"] == (expected.code is None)
        assert recorded.get("code") == expected.code
    else:
        # The difference is still there in the fixture (else the label is stale).
        assert (recorded["accepted"], recorded.get("code")) != (
            expected.code is None,
            expected.code,
        )
    root_keys = {key["kid"]: key for key in case["inputs"]["profile_keys"]}
    hop = case["tokens"][-1]
    claims = json.loads(hop["payload_text"]) if hop["binding"] is not None else {}
    options: dict[str, Any] = {
        "root_keys": root_keys,
        "kind": "checkout",
        "expected_aud": claims.get("aud"),
        "expected_nonce": claims.get("nonce"),
        "now": NOW,
    }
    if expected.code is None:
        result = verify.verify_chain(case["chain"], **options)
        assert isinstance(result.closed_content, mandates.ClosedCheckoutContent)
        assert result.closed_content.checkout_jwt == recorded["checkout_jwt"]
        assert result.final_presentation == case["chain_split"][-1]
        return
    with pytest.raises(Ap2Error) as excinfo:
        verify.verify_chain(case["chain"], **options)
    assert (excinfo.value.code, excinfo.value.rule) == (expected.code, expected.rule)


def test_our_chain_from_the_fixture_keys_round_trips() -> None:
    by_name = {key["name"]: key for key in _load("keys.json")["keys"]}
    platform = by_name["platform"]["private_jwk"]
    agent = by_name["agent"]["private_jwk"]
    checkout = _load("checkout.json")
    constraints = [AllowedMerchants(allowed=[Merchant(id="shop-a"), Merchant(id="shop-b")])]
    opened = mandates.issue_open_checkout(
        constraints,
        agent_jwk=keys.public_jwk(agent),
        consent_key=platform,
        iat=NOW - 100,
        exp=NOW + 3600,
    )
    text = mandates.close_checkout(
        opened,
        agent_key=agent,
        checkout_jwt=checkout["checkout_jwt"],
        aud="https://shop.test",
        now=NOW,
        nonce="n-1",
    )
    kid = keys.kid_of(platform)
    assert kid == by_name["platform"]["thumbprint"]
    result = verify.verify_chain(
        text,
        root_keys={kid: by_name["platform"]["public_jwk"]},
        own_root_kids={kid},
        kind="checkout",
        expected_aud="https://shop.test",
        expected_nonce="n-1",
        now=NOW,
    )
    assert result.open_content is not None
    assert result.open_content.constraints == constraints
    assert result.agent_jwk == keys.public_jwk(agent)
    assert result.closed_content.checkout_jwt == checkout["checkout_jwt"]
    assert result.closed_content.checkout_hash == checkout["checkout_hash"]
    assert hashing.sd_hash(checkout["checkout_jwt"]) == checkout["checkout_hash"]
    assert sdjwt.split_chain(text) == [opened, text.split("~~")[1]]
