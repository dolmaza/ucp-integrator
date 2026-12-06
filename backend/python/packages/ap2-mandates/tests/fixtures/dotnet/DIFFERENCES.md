# Where the .NET fixtures differ from part 04 of the build specification

Written by T07a from the fixtures in this folder. "Spec" means `04-mandates-tests-mockclient.md` and `00-decisions.md`.
T07 and T09 decide, per item, whether a test accepts the fixture, expects a refusal, or marks it
`xfail(strict=True)` with a request to the gateway owners.

## Verdicts that differ (the .NET verifier and the spec give different results or codes)

1. `mandates.json` `chain_nested_issuer_jwt_hash`: .NET accepts a hop bound by `issuer_jwt_hash`
   (CheckoutMandateVerifier.cs:237-256). Spec 2.3 and V10: we always use `sd_hash`, never `issuer_jwt_hash` [I].
2. `negatives.json` `open_left_unclosed` (and `mandates.json` `open_checkout`): .NET answers
   `mandate_scope_mismatch` (CheckoutMandateVerifier.cs:149-152). Spec V14 with D4 row 9: `mandate_invalid_signature`.
3. `negatives.json` `checkout_hash_mismatch`: .NET answers `mandate_invalid_signature`
   (CheckoutMandateVerifier.cs:165-168). Spec V18 with D4 row 9: `mandate_scope_mismatch`.
4. `mandates.json` `chain_clear`: the open content has no `iat` (MandateIssuer.cs:37-43); .NET checks `iat` only when
   present (CheckoutMandateVerifier.cs:297). Spec 2.4 and V15 put `iat` and `exp` on every token.
5. `mandates.json` `single_closed_clear`, `chain_clear`: `checkout_jwt` is in clear in the closed content
   (MandateIssuer.cs:64-71). Spec 2.7: it is an object-property disclosure. The spec does not say whether our verifier
   refuses the clear form (V18 says "its disclosed `checkout_jwt`").

## Format details that differ but should not change a verdict

6. JSON text: .NET's default `System.Text.Json` encoder escapes `+` and HTML-sensitive and non-ASCII characters, so
   every header reads `"typ":"dc+sd-jwt"` / `"kb+sd-jwt"`. Valid JSON; a verifier must compare parsed values,
   never header or disclosure bytes. Python-built tokens will not equal .NET-built tokens byte for byte.
7. Salt: 32 lowercase hex digits (Guid "N", Mandates.cs:22). Spec 2.2: 16 random bytes, base64url. RFC 9901 does not
   fix the salt form; a verifier should accept any string.
8. Root `kid`: test names (`platform_2026`, `platform_ap2_1`). Spec 2.3: the RFC 7638 thumbprint for our consent key.
   The gateway's own business key in `checkout.json` does use the thumbprint.
9. Hop `aud` is `https://shop.test` (Mandates.cs:59) or `https://agents.shop.test` (MandateIssuer.cs:51); hop `nonce` is
   `n-1` or 32 hex digits. Tests pass these as `expected_aud`/`expected_nonce`, or `None`.
10. `checkout_jwt` in the cases built from `Mandates.cs` is the unsigned stand-in
    `eyJhbGciOiJFUzI1NiJ9.eyJpZCI6ImNoa18xIn0.c2ln` of CheckoutMandateVerifierTests.cs:9. Its signature does not verify;
    the chain verifier does not check it. The `MandateIssuer` cases carry the real signed checkout of `checkout.json`.

## .NET behaviour the spec refuses but that no fixture exercises

11. .NET accepts a hop without `aud` and `nonce` (CheckoutMandateVerifier.cs:24-27; issue 9). Spec V12, V13.
12. .NET accepts a trailing Key Binding JWT on the last token (CheckoutMandateVerifier.cs:132-139; issue 9). Spec V4, D4 row 10.
13. .NET exempts `nbf` from the unchanged-claims rule (CheckoutMandateVerifier.cs:174). Spec 2.5 lists only `vct`,
    `constraints`, `cnf`, `iat`, `exp`.
14. .NET also reads `cnf` from the top level of a token's payload (CheckoutMandateVerifier.cs:117). Spec 2.3: `cnf`
    sits inside the open content only.

## JCS note (no difference, a trap)

15. `checkout.json` `jcs_numbers`: integers beyond 2^53 come out rounded through an IEEE double
    (`9007199254740993` gives `9007199254740992`), as RFC 8785 section 3.2.2.3 requires. A Python JCS that writes
    Python `int` values unchanged will differ there. The R9 checkout itself holds no such integer.
