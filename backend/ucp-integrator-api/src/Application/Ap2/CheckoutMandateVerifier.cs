using System.Text.Json;
using System.Text.Json.Nodes;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Abstractions.Ucp;
using UcpIntegrator.Application.Ucp.Signatures;

namespace UcpIntegrator.Application.Ap2;

/// <summary>A checkout mandate that verified: the closed mandate, the open mandates above it, and the checkout JWT it approves.</summary>
/// <param name="OpenMandates">Empty for a human-present mandate; the user-approved open mandates for an autonomous one.</param>
public sealed record VerifiedCheckoutMandate(JsonObject Closed, IReadOnlyList<JsonObject> OpenMandates, string CheckoutJwt)
{
    /// <summary>The buyer was not present: an agent closed a mandate the user approved as open (AP2 v0.2, Modes).</summary>
    public bool IsAutonomous => OpenMandates.Count > 0;
}

/// <summary>
/// Verifies an AP2 v0.2 checkout mandate (<c>ap2.checkout_mandate</c>) as the Merchant role must (specification.md,
/// Verification: Merchant), for the trusted platform provider model: the root token is signed by a key in the agent
/// platform's profile <c>keys[]</c>. Each further hop of a delegation chain is a KB-SD-JWT signed by the key its
/// predecessor confirms in <c>cnf</c> and bound to it by <c>sd_hash</c> or <c>issuer_jwt_hash</c>. The terminal mandate
/// must be a closed checkout mandate whose <c>checkout_hash</c> is the hash of its <c>checkout_jwt</c>.
/// </summary>
/// <remarks>
/// A delegated hop is a Key Binding JWT too (draft-gco-oauth-delegate-sd-jwt §5.1.4), so it must carry <c>aud</c> and
/// <c>nonce</c> (RFC 9901 §4.3), and the closing one must name this business in <c>aud</c>. UCP defines no nonce
/// exchange, so the value of <c>nonce</c> is the agent's own; replay is bounded by the checkout JWT, which names one
/// checkout session that completes only once. A hop's claims, <c>cnf</c> included, are read from its delegate
/// payload only (§6 step 3.1), and no Key Binding JWT may follow a delegated hop: the AP2 reference SDK neither
/// writes nor accepts that form.
/// </remarks>
public sealed class CheckoutMandateVerifier(IPlatformProfileFetcher profiles, IJwkSignatureVerifier signatures, TimeProvider clock)
{
    public const string ClosedType = "mandate.checkout.1";
    public const string OpenType = "mandate.checkout.open.1";

    /// <summary>A closed checkout mandate plus at most one open mandate above it (AP2 v0.2 defines no deeper delegation).</summary>
    public const int MaxChainLength = 2;

    private const int MaxMandateLength = 64 * 1024;
    private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(5);

    private static readonly string[] TerminalTypes = ["kb+sd-jwt", "kb-sd-jwt"];
    private static readonly string[] IntermediateTypes = ["kb+sd-jwt+kb", "kb-sd-jwt+kb"];

    /// <param name="audiences">The hosts this business answers to (storefront, gateway): what a mandate's <c>aud</c> may name.</param>
    public async Task<(VerifiedCheckoutMandate? Mandate, Ap2Failure? Failure)> VerifyAsync(
        string mandate, Uri agentProfileUrl, IReadOnlyCollection<string> audiences, CancellationToken cancellationToken)
    {
        if (mandate.Length > MaxMandateLength)
        {
            return Fail(Ap2Failure.InvalidSignature("The checkout mandate is too large."));
        }

        var segments = SdJwt.SplitChain(mandate);
        if (segments.Count > MaxChainLength)
        {
            return Fail(Ap2Failure.InvalidSignature($"A checkout mandate chain has at most {MaxChainLength} tokens."));
        }

        List<SdJwt> tokens = [];
        foreach (var segment in segments)
        {
            if (SdJwt.Parse(segment) is not { } token)
            {
                return Fail(Ap2Failure.InvalidSignature("The checkout mandate is not an SD-JWT."));
            }

            tokens.Add(token);
        }

        var root = await RootKeyAsync(tokens[0], agentProfileUrl, cancellationToken);
        if (root.Failure is not null)
        {
            return Fail(root.Failure);
        }

        List<JsonObject> effective = [];
        var unprovenHolder = false;
        var key = root.Key!;
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            var terminal = i == tokens.Count - 1;
            if (i > 0)
            {
                var typ = token.Jwt.Type;
                if (typ is null || !(TerminalTypes.Contains(typ) || IntermediateTypes.Contains(typ)) || TerminalTypes.Contains(typ) != terminal)
                {
                    return Fail(Ap2Failure.InvalidSignature("A delegated mandate does not carry the KB-SD-JWT type its place in the chain needs."));
                }
            }

            var verified = Verify(token, key);
            if (verified.Failure is not null)
            {
                return Fail(verified.Failure);
            }

            var payload = verified.Payload!;
            if (i > 0)
            {
                var binding = CheckBinding(payload, tokens[i - 1]) ?? CheckPresentation(payload, terminal ? audiences : null);
                if (binding is not null)
                {
                    return Fail(binding);
                }
            }

            var items = DelegateItems(payload);
            if (items is null || items.Count != 1)
            {
                return Fail(Ap2Failure.InvalidSignature("Each mandate must disclose exactly one delegated mandate."));
            }

            var item = items[0];
            var time = CheckTime(payload) ?? CheckTime(item);
            if (time is not null)
            {
                return Fail(time);
            }

            // Only what the delegate payload says counts: a `cnf` beside it is not the mandate's.
            var confirmed = Confirmation(item);
            if (!terminal)
            {
                if (confirmed is null)
                {
                    return Fail(Ap2Failure.InvalidSignature("An open mandate must confirm the key that closes it (`cnf.jwk`)."));
                }

                key = confirmed;
            }
            else if (i > 0 && Confirmation(item) is not null)
            {
                return Fail(Ap2Failure.InvalidSignature("A closed mandate must not delegate further (`cnf`)."));
            }

            if (token.KeyBinding is { } kb)
            {
                // A delegated hop is the key binding of the token before it. Only a mandate that is one SD-JWT can
                // carry a Key Binding JWT of its own (RFC 9901 §4.3).
                if (tokens.Count > 1)
                {
                    return Fail(Ap2Failure.InvalidSignature("A Key Binding JWT may follow only a mandate that is a single SD-JWT, not a delegation chain."));
                }

                var keyBinding = VerifyKeyBinding(kb, token, confirmed, audiences);
                if (keyBinding is not null)
                {
                    return Fail(keyBinding);
                }
            }
            else if (tokens.Count == 1 && confirmed is not null)
            {
                unprovenHolder = true;
            }

            effective.Add(item);
        }

        var closed = effective[^1];
        if (CompactJws.Text(closed, "vct") != ClosedType)
        {
            return Fail(Ap2Failure.ScopeMismatch($"The mandate is not a closed checkout mandate (`vct` must be `{ClosedType}`)."));
        }

        if (unprovenHolder)
        {
            // The mandate is bound to a holder's key, so only that holder may present it. Without the proof, anyone
            // who saw the mandate could (security review M1: the proof was checked only when it was sent).
            return Fail(Ap2Failure.InvalidSignature(
                "The mandate confirms a holder key (`cnf`) but carries no Key Binding JWT proving that its holder presents it."));
        }

        var opens = effective[..^1];
        if (opens.Any(o => CompactJws.Text(o, "vct") != OpenType))
        {
            return Fail(Ap2Failure.ScopeMismatch($"A delegating mandate is not an open checkout mandate (`vct` must be `{OpenType}`)."));
        }

        if (CompactJws.Text(closed, "checkout_jwt") is not { } checkoutJwt || CompactJws.Text(closed, "checkout_hash") is not { } checkoutHash)
        {
            return Fail(Ap2Failure.InvalidSignature("The closed checkout mandate must disclose `checkout_jwt` and `checkout_hash`."));
        }

        if (!string.Equals(SdJwt.Hash(checkoutJwt, tokens[^1].DigestAlgorithm), checkoutHash, StringComparison.Ordinal))
        {
            return Fail(Ap2Failure.InvalidSignature("The mandate's `checkout_hash` is not the hash of its `checkout_jwt`."));
        }

        foreach (var open in opens)
        {
            foreach (var (claim, value) in open)
            {
                if (claim is "vct" or "cnf" or "constraints" or "iat" or "exp" or "nbf")
                {
                    continue;
                }

                if (!JsonNode.DeepEquals(value, closed[claim]))
                {
                    return Fail(Ap2Failure.ScopeMismatch($"The closed mandate changes `{claim}`, which the open mandate fixed."));
                }
            }
        }

        return (new VerifiedCheckoutMandate(closed, opens, checkoutJwt), null);
    }

    private async Task<(JsonObject? Key, Ap2Failure? Failure)> RootKeyAsync(SdJwt token, Uri agentProfileUrl, CancellationToken cancellationToken)
    {
        if (token.Jwt.Header.ContainsKey("x5c"))
        {
            return (null, Ap2Failure.MissingKey("Mandates from a user credential (`x5c`) are not accepted; sign with a key from the platform profile."));
        }

        if (token.Jwt.KeyId is not { Length: > 0 } keyId)
        {
            return (null, Ap2Failure.MissingKey("The mandate does not name its signing key (`kid`)."));
        }

        var profile = await profiles.FetchAsync(agentProfileUrl, cancellationToken);
        var key = profile.IsSuccess ? ProfileKeys.Find(profile.Value, keyId) : null;
        if (key is null)
        {
            var refreshed = await profiles.RefreshAsync(agentProfileUrl, cancellationToken);
            key = refreshed.IsSuccess ? ProfileKeys.Find(refreshed.Value, keyId) : null;
        }

        return key is null
            ? (null, Ap2Failure.MissingKey($"The platform profile publishes no signing key `{keyId}`."))
            : (key, null);
    }

    private (JsonObject? Payload, Ap2Failure? Failure) Verify(SdJwt token, JsonObject key)
    {
        var jwt = token.Jwt;
        if (!AlgorithmMatches(jwt.Algorithm, key))
        {
            return (null, Ap2Failure.InvalidSignature("The mandate is signed with an algorithm its key does not support; AP2 requires ES256, ES384 or ES512."));
        }

        if (signatures.Verify(key, jwt.SigningInput, jwt.Signature) != JwkVerification.Valid)
        {
            return (null, Ap2Failure.InvalidSignature("The mandate signature does not verify."));
        }

        if (jwt.PayloadObject() is not { } payload)
        {
            return (null, Ap2Failure.InvalidSignature("The mandate payload is not a JSON object."));
        }

        var resolved = token.Resolve(payload, out var problem);
        return resolved is null ? (null, Ap2Failure.InvalidSignature(problem!)) : (resolved, null);
    }

    /// <summary>A hop commits to its predecessor (draft-gco-oauth-delegate-sd-jwt §5.1.4): exactly one of the two hashes.</summary>
    private static Ap2Failure? CheckBinding(JsonObject payload, SdJwt previous)
    {
        var sdHash = CompactJws.Text(payload, "sd_hash");
        var issuerHash = CompactJws.Text(payload, "issuer_jwt_hash");
        if ((sdHash is null) == (issuerHash is null))
        {
            return Ap2Failure.InvalidSignature("A delegated mandate must carry exactly one of `sd_hash` and `issuer_jwt_hash`.");
        }

        if (payload["iat"] is null)
        {
            return Ap2Failure.InvalidSignature("A delegated mandate must carry `iat`.");
        }

        var algorithm = previous.DigestAlgorithm;
        var expected = sdHash is not null ? SdJwt.Hash(previous.Presentation, algorithm) : SdJwt.Hash(previous.IssuerJwt, algorithm);
        return string.Equals(expected, sdHash ?? issuerHash, StringComparison.Ordinal)
            ? null
            : Ap2Failure.InvalidSignature("A delegated mandate is not bound to the mandate it closes.");
    }

    /// <summary>
    /// What a Key Binding JWT must say besides its hash (RFC 9901 §4.3): <c>aud</c> and <c>nonce</c>.
    /// </summary>
    /// <param name="audiences">When given, <c>aud</c> must name one of these hosts; null for a hop that is not the last.</param>
    private static Ap2Failure? CheckPresentation(JsonObject payload, IReadOnlyCollection<string>? audiences)
    {
        if (CompactJws.Text(payload, "nonce") is not { Length: > 0 })
        {
            return Ap2Failure.InvalidSignature("A delegated mandate must carry a `nonce`.");
        }

        List<string> named = payload["aud"] switch
        {
            JsonArray many when many.Count > 0 && many.All(a => a is JsonValue v && v.TryGetValue<string>(out _)) => [.. many.Select(a => a!.GetValue<string>())],
            JsonValue one when one.TryGetValue<string>(out var text) && text.Length > 0 => [text],
            _ => [],
        };
        if (named.Count == 0)
        {
            return Ap2Failure.InvalidSignature("A delegated mandate must carry an `aud`.");
        }

        return audiences is null || named.Any(a => audiences.Contains(HostOf(a), StringComparer.OrdinalIgnoreCase))
            ? null
            : Ap2Failure.ScopeMismatch("The mandate was made out to another party (`aud`). It must name this business: its storefront or this gateway.");
    }

    /// <summary>The host an audience names: of a URL, or the value itself when it is a bare host.</summary>
    private static string HostOf(string audience) =>
        Uri.TryCreate(audience, UriKind.Absolute, out var url) && url.Scheme is "https" or "http" ? url.Host : audience.TrimEnd('/');

    /// <summary>A trailing Key Binding JWT (RFC 9901 §4.3): signed by the confirmed key, bound by <c>sd_hash</c>.</summary>
    private Ap2Failure? VerifyKeyBinding(CompactJws kb, SdJwt token, JsonObject? confirmed, IReadOnlyCollection<string> audiences)
    {
        if (confirmed is null)
        {
            return Ap2Failure.MissingKey("The mandate carries a Key Binding JWT but confirms no key (`cnf.jwk`).");
        }

        if (kb.Type != "kb+jwt" || !AlgorithmMatches(kb.Algorithm, confirmed)
            || signatures.Verify(confirmed, kb.SigningInput, kb.Signature) != JwkVerification.Valid)
        {
            return Ap2Failure.InvalidSignature("The mandate's Key Binding JWT does not verify.");
        }

        if (kb.PayloadObject() is not { } payload || payload["iat"] is null
            || !string.Equals(CompactJws.Text(payload, "sd_hash"), SdJwt.Hash(token.Presentation, token.DigestAlgorithm), StringComparison.Ordinal))
        {
            return Ap2Failure.InvalidSignature("The mandate's Key Binding JWT is not bound to it.");
        }

        return CheckPresentation(payload, audiences) ?? CheckTime(payload);
    }

    private Ap2Failure? CheckTime(JsonObject claims)
    {
        var now = clock.GetUtcNow();
        if (claims["exp"] is { } exp)
        {
            if (!TryEpoch(exp, out var expires))
            {
                return Ap2Failure.InvalidSignature("The mandate's `exp` is not a number.");
            }

            if (now > expires + ClockSkew)
            {
                return Ap2Failure.Expired("The checkout mandate has expired.");
            }
        }

        if (claims["iat"] is { } iat)
        {
            if (!TryEpoch(iat, out var issued))
            {
                return Ap2Failure.InvalidSignature("The mandate's `iat` is not a number.");
            }

            if (issued > now + ClockSkew)
            {
                return Ap2Failure.InvalidSignature("The checkout mandate was issued in the future.");
            }
        }

        return null;
    }

    private static bool TryEpoch(JsonNode node, out DateTimeOffset value)
    {
        value = default;
        if (!CompactJws.TryInteger(node, out var seconds) || seconds is < 0 or > 253402300799)
        {
            return false;
        }

        value = DateTimeOffset.FromUnixTimeSeconds(seconds);
        return true;
    }

    /// <summary>The mandate content: the disclosed <c>delegate_payload</c> items, or the payload itself when it has none.</summary>
    private static List<JsonObject>? DelegateItems(JsonObject payload) => payload["delegate_payload"] switch
    {
        null => [payload],
        JsonArray items when items.All(i => i is JsonObject) => [.. items.Cast<JsonObject>()],
        _ => null,
    };

    private static JsonObject? Confirmation(JsonObject claims) =>
        claims["cnf"] is JsonObject cnf && cnf["jwk"] is JsonObject jwk && !jwk.ContainsKey("d") ? jwk : null;

    private static bool AlgorithmMatches(string? algorithm, JsonObject key) => (algorithm, CompactJws.Text(key, "kty"), CompactJws.Text(key, "crv")) switch
    {
        ("ES256", "EC", "P-256") => true,
        ("ES384", "EC", "P-384") => true,
        ("ES512", "EC", "P-521") => true,
        _ => false,
    };

    private static (VerifiedCheckoutMandate? Mandate, Ap2Failure? Failure) Fail(Ap2Failure failure) => (null, failure);
}
