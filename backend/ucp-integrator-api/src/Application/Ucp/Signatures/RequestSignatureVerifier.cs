using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Abstractions.Ucp;
using UcpIntegrator.Application.Ucp.Http;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Ucp.Signatures;

/// <summary>
/// Verifies an agent's RFC 9421 request signatures against the keys its UCP profile publishes, following the
/// overview's Identity Resolution Algorithm: each signature is tried on its own and the request is authenticated when
/// one verifies. Keys are resolved through <c>UCP-Agent</c> only; a dual-audience Web Bot Auth signature resolves the
/// same way, its <c>kid</c> being the key's thumbprint.
/// </summary>
public sealed class RequestSignatureVerifier(
    IPlatformProfileFetcher profiles, IJwkSignatureVerifier crypto, TimeProvider clock, IOptions<UcpOptions> options)
{
    public const string SignatureHeader = "Signature";
    public const string SignatureInputHeader = "Signature-Input";
    public const string SignatureAgentHeader = "Signature-Agent";
    public const string WebBotAuthTag = "web-bot-auth";

    /// <summary>A request may carry several signatures (RFC 9421 §4.3); past this many the rest are not tried.</summary>
    private const int MaxSignatures = 5;

    public async Task<SignatureVerification> VerifyAsync(HttpMessageView request, Uri profileUrl, CancellationToken cancellationToken)
    {
        var signatureHeader = request.Header(SignatureHeader);
        var inputHeader = request.Header(SignatureInputHeader);
        if (signatureHeader is null && inputHeader is null)
        {
            return SignatureVerification.NotSigned;
        }

        if (signatureHeader is null || inputHeader is null)
        {
            return SignatureVerification.Failed(UcpErrors.SignatureMissing("Send both Signature and Signature-Input."));
        }

        if (!StructuredFields.TryParseDictionary(inputHeader, out var inputs) || !StructuredFields.TryParseDictionary(signatureHeader, out var signatures)
            || inputs.Count == 0)
        {
            return SignatureVerification.Failed(UcpErrors.SignatureInvalid("Signature and Signature-Input must be RFC 8941 dictionaries."));
        }

        JsonNode? profile = null;
        var refreshed = false;
        Error? firstFailure = null;
        foreach (var (label, input) in inputs.Take(MaxSignatures))
        {
            if (!signatures.TryGetValue(label, out var signature) || signature.Value is not byte[] signatureBytes)
            {
                firstFailure ??= UcpErrors.SignatureInvalid($"Signature-Input {label} has no matching byte-sequence Signature member.");
                continue;
            }

            var check = Check(request, label, input);
            if (check.Error is { } invalid)
            {
                firstFailure ??= invalid;
                continue;
            }

            if (profile is null)
            {
                var fetched = await profiles.FetchAsync(profileUrl, cancellationToken);
                if (fetched.IsFailure)
                {
                    return SignatureVerification.Failed(fetched.Error);
                }

                profile = fetched.Value;
            }

            var key = ProfileKeys.Find(profile, check.KeyId!);
            if (key is null && !refreshed)
            {
                // An unknown kid may be a key the agent just rotated in: look once past the cache (signatures.md, Key Discovery).
                refreshed = true;
                var again = await profiles.RefreshAsync(profileUrl, cancellationToken);
                if (again.IsSuccess)
                {
                    profile = again.Value;
                    key = ProfileKeys.Find(profile, check.KeyId!);
                }
            }

            if (key is null)
            {
                firstFailure ??= UcpErrors.KeyNotFound(check.KeyId!);
                continue;
            }

            var keyCheck = CheckKey(key, input, check);
            if (keyCheck is not null)
            {
                firstFailure ??= keyCheck;
                continue;
            }

            if (!SignatureBase.TryBuild(request, input, out var signatureBase, out var failure))
            {
                firstFailure ??= UcpErrors.SignatureInvalid($"Signature {label}: {failure}.");
                continue;
            }

            // P-521 is verifiable for AP2 mandates, but RFC 9421 registers no algorithm for it.
            var verification = key["crv"]?.GetValueKind() == System.Text.Json.JsonValueKind.String && (string?)key["crv"] == "P-521"
                ? JwkVerification.Unsupported
                : crypto.Verify(key, Encoding.ASCII.GetBytes(signatureBase), signatureBytes);
            switch (verification)
            {
                case JwkVerification.Valid:
                    return SignatureVerification.Verified(check.KeyId!);
                case JwkVerification.Unsupported:
                    firstFailure ??= UcpErrors.AlgorithmUnsupported(check.KeyId!);
                    break;
                default:
                    firstFailure ??= UcpErrors.SignatureInvalid($"Request signature verification failed for key kid={check.KeyId}.");
                    break;
            }
        }

        return SignatureVerification.Failed(firstFailure ?? UcpErrors.SignatureInvalid("No signature verified."));
    }

    /// <summary>Parameters, freshness and coverage: what can be judged before any key is fetched.</summary>
    private InputCheck Check(HttpMessageView request, string label, SfItem input)
    {
        if (input.InnerList is not { } components)
        {
            return InputCheck.Invalid($"Signature-Input {label} is not an inner list of components.");
        }

        if (input.TextParameter("keyid") is not { Length: > 0 } keyId)
        {
            return InputCheck.Invalid($"Signature-Input {label} names no keyid.");
        }

        var tag = input.TextParameter("tag");
        var webBotAuth = tag == WebBotAuthTag;
        if (tag is not null && !webBotAuth)
        {
            return InputCheck.Invalid($"Signature {label} has tag \"{tag}\", which UCP does not accept.");
        }

        var now = clock.GetUtcNow();
        var skew = options.Value.SignatureClockSkew;
        var created = input.IntegerParameter("created") is { } createdAt ? DateTimeOffset.FromUnixTimeSeconds(createdAt) : (DateTimeOffset?)null;
        var expires = input.IntegerParameter("expires") is { } expiresAt ? DateTimeOffset.FromUnixTimeSeconds(expiresAt) : (DateTimeOffset?)null;
        // UCP makes created optional on its own signatures (signatures.md, Replay Protection): what stops a replay is
        // the signed Idempotency-Key every state-changing request must carry, which the pipeline insists on. A
        // signature that does carry created is still held to it. Web Bot Auth keeps both of its time bounds.
        if (webBotAuth && (created is null || expires is null))
        {
            return InputCheck.Invalid($"Web Bot Auth signature {label} must carry created and expires.");
        }

        if (created > now + skew)
        {
            return InputCheck.Invalid($"Signature {label} was created in the future; check the signer's clock.");
        }

        if (created < now - options.Value.SignatureMaxAge - skew)
        {
            return InputCheck.Invalid($"Signature {label} is older than {options.Value.SignatureMaxAge.TotalSeconds:0} seconds; sign each request afresh.");
        }

        if (expires < now - skew)
        {
            return InputCheck.Invalid($"Signature {label} has expired.");
        }

        if (MissingCoverage(request, label, components, webBotAuth) is { } missing)
        {
            return InputCheck.Invalid($"Signature {label} must cover {missing}.");
        }

        return new InputCheck(keyId, webBotAuth, null);
    }

    /// <summary>The coverage gate (signatures.md, REST Request Signing; IRA step 5): the target, the body and the identity headers.</summary>
    private static string? MissingCoverage(HttpMessageView request, string label, IReadOnlyList<SfItem> components, bool webBotAuth)
    {
        bool Covers(string name) => components.Any(c => c.Text == name && c.Parameters.Count == 0);

        List<string> required = ["@method", "@authority", "@path"];
        if (request.Query is not null)
        {
            required.Add("@query");
        }

        if (request.HasBody)
        {
            required.Add("content-digest");
            required.Add("content-type");
        }

        foreach (var header in new[] { "ucp-agent", "idempotency-key" })
        {
            if (request.Header(header) is not null)
            {
                required.Add(header);
            }
        }

        if (required.FirstOrDefault(r => !Covers(r)) is { } missing)
        {
            return missing;
        }

        // Web Bot Auth names its agent in Signature-Agent and must sign the member for this label (ADR-0012).
        // Other signatures that send the header may cover it whole or by that member.
        var keyedAgent = $"\"signature-agent\";key=\"{label}\"";
        bool CoversKeyed(SfItem c) =>
            c.Text == "signature-agent" && c.Parameters.Count == 1 && c.Parameters.GetValueOrDefault("key") as string == label;
        if (webBotAuth)
        {
            return request.Header(SignatureAgentHeader) is not null && components.Any(CoversKeyed) ? null : keyedAgent;
        }

        var coversAgent = components.Any(c => CoversKeyed(c) || (c.Text == "signature-agent" && c.Parameters.Count == 0));
        return request.Header(SignatureAgentHeader) is not null && !coversAgent ? keyedAgent : null;
    }

    private static Error? CheckKey(JsonObject key, SfItem input, InputCheck check)
    {
        // RFC 9421 alg is optional and UCP leaves it out; when sent it must agree with the key (§3.2, step 6).
        if (input.TextParameter("alg") is { } alg && !AlgorithmMatches(alg, key))
        {
            return UcpErrors.SignatureInvalid($"The alg \"{alg}\" does not match key kid={check.KeyId}.");
        }

        if (check.WebBotAuth && JwkThumbprint.Compute(key) != check.KeyId)
        {
            return UcpErrors.SignatureInvalid($"A Web Bot Auth keyid must be the key's RFC 7638 thumbprint; kid={check.KeyId} is not.");
        }

        return null;
    }

    private static bool AlgorithmMatches(string alg, JsonObject key)
    {
        var curve = key["crv"] is JsonValue value && value.TryGetValue<string>(out var crv) ? crv : null;
        return (alg, curve) switch
        {
            ("ecdsa-p256-sha256" or "ES256", "P-256") => true,
            ("ecdsa-p384-sha384" or "ES384", "P-384") => true,
            ("ed25519" or "EdDSA", "Ed25519") => true,
            _ => false,
        };
    }

    private sealed record InputCheck(string? KeyId, bool WebBotAuth, Error? Error)
    {
        public static InputCheck Invalid(string detail) => new(null, false, UcpErrors.SignatureInvalid(detail));
    }
}
