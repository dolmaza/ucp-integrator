#:project ../../../ucp-integrator-api/src/Application/UcpIntegrator.Application.csproj
#:property PublishAot=false
#:property TreatWarningsAsErrors=false

// T07a: interop fixtures for the Python ap2-mandates package, written by the team's .NET logic.
//
// What comes from the gateway's real assemblies (referenced above, not copied):
//   UcpIntegrator.Application.Ap2.Jcs                    (RFC 8785 canonical bytes of the checkout)
//   UcpIntegrator.Application.Ap2.MerchantAuthorization  (SignAsync, Attach, VerifyCheckoutJwtAsync)
//   UcpIntegrator.Application.Ap2.CheckoutMandateVerifier (the verdict recorded for every chain)
//   UcpIntegrator.Application.Ucp.Profile.BusinessProfileBuilder.Jwk (the gateway's published JWK)
// What is copied from the unit-test helpers, which live in a test project and cannot be referenced:
//   Mandates.cs:13-84 (Hash, Disclosure, Closed, Open, Root, Hop, Chain, Token), MandateKey.cs:14-46
//   (public JWK layout, Sign, Jws), MandateIssuer.cs:25-95 (CheckoutJwt, HumanPresent, Autonomous, Closed, Root),
//   EcOnlyVerifier.cs:11-26, FakeProfiles.cs:8-44, FixedClock.cs.
// The only deliberate changes, so the output is stable: fixed keys derived from a name, RFC 6979 deterministic
// ECDSA in place of randomized ECDSA, salts derived from the case name in place of Guid.NewGuid(), fixed times
// in place of DateTimeOffset.UtcNow (MandateIssuer), a fixed nonce in place of a Guid (MandateIssuer).
//
// Every key here is a TEST key, derived from a public string. Never use one outside tests.

using System.Buffers.Text;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Abstractions.Ucp;
using UcpIntegrator.Application.Ap2;
using UcpIntegrator.Application.SigningKeys.Dtos;
using UcpIntegrator.Application.Ucp.Profile;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.SigningKeys;

P256.SelfTest();

var here = AppContext.GetData("EntryPointFileDirectoryPath") as string ?? Directory.GetCurrentDirectory();
var outDir = Path.GetFullPath(args.Length > 0 ? args[0] : Path.Combine(here, "..", "..", "packages", "ap2-mandates", "tests", "fixtures", "dotnet"));
Directory.CreateDirectory(outDir);

// ---- Keys -------------------------------------------------------------------------------------------------------
// Test-helper kids as CheckoutMandateVerifierTests.cs:10-11,57,59,69 and PaymentTests.cs:174 / MandateIssuer.cs:41 use them.
var platform = new FixedKey("platform", "platform_2026");
var agent = new FixedKey("agent", "agent_key");
var stranger = new FixedKey("stranger", "platform_2026");   // CheckoutMandateVerifierTests.cs:57, same kid, other key
var unknown = new FixedKey("unknown", "unknown");           // CheckoutMandateVerifierTests.cs:59
var impostor = new FixedKey("impostor", "agent_key");       // CheckoutMandateVerifierTests.cs:69, same kid, other key
var issuerPlatform = new FixedKey("issuer_platform", "platform_ap2_1"); // MandateIssuer: PaymentTests.cs:174
var issuerAgent = new FixedKey("issuer_agent", "agent");               // MandateIssuer.cs:41
var business = new FixedKey("business", null);              // the gateway's own key: kid = RFC 7638 thumbprint (BusinessProfileBuilder.cs:45)
FixedKey[] allKeys = [platform, agent, stranger, unknown, impostor, issuerPlatform, issuerAgent, business];

// ---- R9 checkout: canonicalised and signed by the gateway's own Jcs and MerchantAuthorization --------------------
const string checkoutText = """
{
  "ucp": {"version": "2026-08-25", "capabilities": [{"version": "2026-08-25", "name": "dev.ucp.shopping.checkout"}]},
  "id": "chk_9f2c1a7e",
  "status": "ready_for_complete",
  "currency": "GEL",
  "buyer": {"full_name": "ნინო ბერიძე", "email": "nino@example.test"},
  "line_items": [
    {
      "quantity": 2,
      "id": "li_1",
      "item": {"title": "ქართული ჩაი „მწვანე“ — 100 გ", "price": 1250, "id": "tea-01"},
      "totals": [{"type": "subtotal", "amount": 2500}, {"type": "total", "amount": 2500}]
    },
    {
      "quantity": 1,
      "id": "li_2",
      "item": {"title": "მთის თაფლი 0.5 კგ", "price": 1899, "id": "honey-02"},
      "totals": [{"type": "subtotal", "amount": 1899}, {"type": "total", "amount": 1899}]
    }
  ],
  "totals": [
    {"type": "subtotal", "amount": 4399},
    {"type": "tax", "amount": 0, "display_text": "დღგ 18% შედის ფასში"},
    {"type": "total", "amount": 4399, "display_text": "43.99 ₾"}
  ],
  "payment": {"handlers": [{"id": "flitt_ap2", "name": "dev.flitt.ap2", "config": {"min_amount": 1.00, "fee_rate": 0.025}}]},
  "metadata": {
    "decimals": {"weight_kg": 0.75, "tax_rate": 0.18, "rating": 4.50, "distance_km": 12.0, "ratio": 0.1, "third": 333333333.33333329},
    "exponents": {"tiny": 1e-7, "small": 0.000001, "big": 1e21, "just_below": 123456789012345680000, "upper_e": 2E-3},
    "signs": {"negative_zero": -0.0, "negative": -4.35, "zero": 0},
    "ordering": {"€": "euro", "\r": "carriage return", "1": "one", "😀": "emoji", "\u0080": "control", "ö": "o umlaut", "Z": "upper", "a": "lower"},
    "text": "line\nbreak \"quoted\" back\\slash tab\t bell\u0007 </tag>   ✓"
  },
  "links": [{"type": "terms_of_service", "url": "https://mock-gateway-a.localhost/terms"}],
  "messages": []
}
""";

var checkout = JsonNode.Parse(checkoutText)!.AsObject();
var businessKeys = new FixedKeyProvider(business);
var published = new PublishedKeys([business.Published()]);
var gatewayClock = new FixedClock(Mandates.Now);
var authorization = new MerchantAuthorization(businessKeys, published, new EcOnlyVerifier(), gatewayClock);
var detached = await authorization.SignAsync(checkout, CancellationToken.None) ?? throw new InvalidOperationException("no active key");
var canonical = Jcs.Canonicalize(Without(checkout, "ap2"));
var attached = MerchantAuthorization.Attach(detached, checkout) ?? throw new InvalidOperationException("attach failed");
var attachedByIssuer = MandateIssuerCopy.CheckoutJwt(Served(checkout, detached), Jcs.Canonicalize);
if (attached != attachedByIssuer)
{
    throw new InvalidOperationException("MerchantAuthorization.Attach and MandateIssuer.CheckoutJwt disagree");
}

var (verifiedCheckout, checkoutFailure) = await authorization.VerifyCheckoutJwtAsync(attached, CancellationToken.None);
var detachedParts = detached.Split('.');

string[] numberTexts =
[
    "0", "-0", "-0.0", "1", "1.0", "12.50", "0.1", "4.35", "0.000001", "1e-7", "2E-3", "1e21", "1e+21", "1E30",
    "123456789012345680000", "9007199254740991", "9007199254740992", "9007199254740993", "-9007199254740993",
    "18446744073709551616", "333333333.33333329", "1.7976931348623157e308", "5e-324", "0.000000000000000000000000001",
];
var numberCases = new JsonArray();
foreach (var text in numberTexts)
{
    numberCases.Add(new JsonObject
    {
        ["input"] = text,
        ["canonical"] = Encoding.UTF8.GetString(Jcs.Canonicalize(JsonNode.Parse(text))),
    });
}

var checkoutFixture = new JsonObject
{
    ["description"] = "R9: one UCP-shaped checkout, canonicalised by the gateway's own Jcs.Canonicalize and signed by its own "
        + "MerchantAuthorization.SignAsync (MerchantAuthorization.cs:27-29), both called from the real assembly. "
        + "Python's checkout_jwt.attach must reproduce payload_b64 (and so checkout_jwt) byte for byte from checkout_text.",
    ["source"] = "src/Application/Ap2/Jcs.cs, src/Application/Ap2/MerchantAuthorization.cs (real code, referenced with #:project)",
    ["inputs"] = new JsonObject
    {
        ["business_key"] = KeyEntry(business),
        ["gateway_public_jwk"] = BusinessProfileBuilder.Jwk(business.Published()),
        ["now"] = Mandates.Now.ToUnixTimeSeconds(),
    },
    ["checkout_text"] = checkoutText,
    ["canonical_text"] = Encoding.UTF8.GetString(canonical),
    ["canonical_b64"] = Base64Url.EncodeToString(canonical),
    ["canonical_sha256_b64"] = Base64Url.EncodeToString(SHA256.HashData(canonical)),
    ["header_text"] = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(detachedParts[0])),
    ["header_b64"] = detachedParts[0],
    ["payload_b64"] = Base64Url.EncodeToString(canonical),
    ["signing_input"] = detachedParts[0] + "." + Base64Url.EncodeToString(canonical),
    ["signature_b64"] = detachedParts[2],
    ["merchant_authorization"] = detached,
    ["checkout_served"] = Served(checkout, detached).ToJsonString(),
    ["checkout_jwt"] = attached,
    ["checkout_hash"] = Mandates.Hash(attached),
    ["dotnet_verdict"] = checkoutFailure is null
        ? new JsonObject { ["accepted"] = true, ["checkout_id"] = verifiedCheckout!["id"]!.DeepClone() }
        : new JsonObject { ["accepted"] = false, ["code"] = checkoutFailure.Code, ["message"] = checkoutFailure.Message },
    ["jcs_numbers"] = numberCases,
};

// ---- Mandates and chains -----------------------------------------------------------------------------------------
const string CheckoutJwt = "eyJhbGciOiJFUzI1NiJ9.eyJpZCI6ImNoa18xIn0.c2ln"; // CheckoutMandateVerifierTests.cs:9
const string ForgedCheckoutJwt = "eyJhbGciOiJFUzI1NiJ9.eyJpZCI6ImNoa18yIn0.c2ln"; // CheckoutMandateVerifierTests.cs:143

var valid = new JsonArray();
var negative = new JsonArray();

// Mandates.cs builders. Each case gets its own salt stream, so adding a case changes no other case.
{
    var m = new Mandates("open_checkout");
    var chain = m.Root(platform, m.Open(agent.PublicJwk), "open");
    valid.Add(await Case(m, "One open checkout mandate as a root token (Mandates.Open + Mandates.Root). Alone it is an "
        + "open mandate left unclosed, which the gateway refuses (CheckoutMandateVerifierTests.cs:122-128).",
        "Mandates.cs:39-51", chain, [platform], [platform, agent]));
}
{
    var m = new Mandates("single_closed_nested");
    var chain = m.Root(platform, m.Closed(CheckoutJwt), "closed");
    valid.Add(await Case(m, "The valid single token: a closed checkout mandate signed by the platform key, checkout_jwt as a "
        + "nested object-property disclosure (HumanPresent_ASingleClosedMandateFromThePlatformKey_Verifies).",
        "CheckoutMandateVerifierTests.cs:24-33; Mandates.cs:24-37,47-51", chain, [platform], [platform]));
}
{
    var m = new Mandates("chain_nested_sd_hash");
    var open = m.Root(platform, m.Open(agent.PublicJwk), "open");
    var chain = Mandates.Chain(open, m.Hop(agent, open, m.Closed(CheckoutJwt), "hop"));
    valid.Add(await Case(m, "The valid open plus closed chain, hop bound by sd_hash, checkout_jwt nested "
        + "(Autonomous_AnOpenMandateClosedByTheAgent_Verifies, issuerJwtHash=false).",
        "CheckoutMandateVerifierTests.cs:35-48; Mandates.cs:53-67", chain, [platform], [platform, agent]));
}
{
    var m = new Mandates("chain_nested_issuer_jwt_hash");
    var open = m.Root(platform, m.Open(agent.PublicJwk), "open");
    var chain = Mandates.Chain(open, m.Hop(agent, open, m.Closed(CheckoutJwt), "hop", issuerJwtHash: true));
    valid.Add(await Case(m, "The same chain with the hop bound by issuer_jwt_hash instead of sd_hash "
        + "(Autonomous_AnOpenMandateClosedByTheAgent_Verifies, issuerJwtHash=true).",
        "CheckoutMandateVerifierTests.cs:35-48; Mandates.cs:53-64", chain, [platform], [platform, agent]));
}

// MandateIssuer.cs builders: checkout_jwt in clear, over the real R9 checkout JWT.
{
    var m = new Mandates("single_closed_clear");
    var chain = MandateIssuerCopy.HumanPresent(m, issuerPlatform, attached);
    valid.Add(await Case(m, "A single closed checkout mandate with checkout_jwt in clear, as MandateIssuer.HumanPresent "
        + "builds it, over the R9 checkout JWT of checkout.json.",
        "MandateIssuer.cs:33,64-82", chain, [issuerPlatform], [issuerPlatform]));
}
{
    var m = new Mandates("chain_clear");
    var chain = MandateIssuerCopy.Autonomous(m, issuerPlatform, issuerAgent, attached);
    valid.Add(await Case(m, "The open plus closed chain as MandateIssuer.Autonomous builds it: checkout_jwt in clear, the "
        + "open mandate without iat, the hop's aud https://agents.shop.test, over the R9 checkout JWT of checkout.json.",
        "MandateIssuer.cs:35-56,64-82", chain, [issuerPlatform], [issuerPlatform, issuerAgent]));
}

// Negative cases of CheckoutMandateVerifierTests.cs that are a matter of bytes (not the two time cases, not key rotation).
{
    var m = new Mandates("root_kid_not_published");
    var chain = m.Root(unknown, m.Closed(CheckoutJwt), "closed");
    negative.Add(await Case(m, "The root names a kid the platform profile does not publish.",
        "CheckoutMandateVerifierTests.cs:54-63 (AKeyThePlatformDoesNotPublish_IsAgentMissingKey, first assertion)",
        chain, [platform], [unknown]));
}
{
    var m = new Mandates("root_signed_by_other_key_same_kid");
    var chain = m.Root(stranger, m.Closed(CheckoutJwt), "closed");
    negative.Add(await Case(m, "The root names the published kid but is signed by another key.",
        "CheckoutMandateVerifierTests.cs:54-63 (AKeyThePlatformDoesNotPublish_IsAgentMissingKey, second assertion)",
        chain, [platform], [stranger]));
}
{
    var m = new Mandates("hop_signed_by_other_key");
    var open = m.Root(platform, m.Open(agent.PublicJwk), "open");
    var chain = Mandates.Chain(open, m.Hop(impostor, open, m.Closed(CheckoutJwt), "hop"));
    negative.Add(await Case(m, "The hop is signed by a key other than the one the open mandate confirms in cnf.jwk.",
        "CheckoutMandateVerifierTests.cs:65-73 (AHopNotSignedByTheConfirmedKey_IsInvalid)",
        chain, [platform], [platform, agent, impostor]));
}
{
    var m = new Mandates("hop_bound_to_other_mandate");
    var open = m.Root(platform, m.Open(agent.PublicJwk), "open");
    var otherOpen = m.Root(platform, m.Open(agent.PublicJwk), "other_open");
    var chain = Mandates.Chain(open, m.Hop(agent, otherOpen, m.Closed(CheckoutJwt), "hop"));
    negative.Add(await Case(m, "The hop's sd_hash is over another open mandate, not the one in the chain.",
        "CheckoutMandateVerifierTests.cs:75-86 (AHopBoundToAnotherMandate_IsInvalid)",
        chain, [platform], [platform, agent]));
}
{
    var m = new Mandates("intermediate_type_at_end");
    var open = m.Root(platform, m.Open(agent.PublicJwk), "open");
    var chain = Mandates.Chain(open, m.Hop(agent, open, m.Closed(CheckoutJwt), "hop", terminal: false));
    negative.Add(await Case(m, "The last token carries the intermediate type kb+sd-jwt+kb.",
        "CheckoutMandateVerifierTests.cs:88-95 (AnIntermediateTypeAtTheEnd_IsInvalid)",
        chain, [platform], [platform, agent]));
}
{
    var m = new Mandates("checkout_hash_mismatch");
    var chain = m.Root(platform, m.Closed(CheckoutJwt, checkoutHash: Mandates.Hash("other")), "closed");
    negative.Add(await Case(m, "checkout_hash is not the hash of the disclosed checkout_jwt.",
        "CheckoutMandateVerifierTests.cs:115-120 (ACheckoutHashThatIsNotTheJwtsHash_IsInvalid)",
        chain, [platform], [platform]));
}
{
    var m = new Mandates("open_left_unclosed");
    var chain = m.Root(platform, m.Open(agent.PublicJwk), "open");
    negative.Add(await Case(m, "A chain of one open mandate: nothing closes it.",
        "CheckoutMandateVerifierTests.cs:122-128 (AnOpenMandateLeftUnclosed_IsAScopeMismatch)",
        chain, [platform], [platform, agent]));
}
{
    var m = new Mandates("tampered_disclosure");
    var mandate = m.Root(platform, m.Closed(CheckoutJwt), "closed");
    var forged = m.Root(platform, m.Closed(ForgedCheckoutJwt), "forged");
    var chain = mandate[..mandate.IndexOf('~', StringComparison.Ordinal)] + forged[forged.IndexOf('~', StringComparison.Ordinal)..];
    negative.Add(await Case(m, "The JWT of one closed mandate with the disclosures of another (checkout chk_2).",
        "CheckoutMandateVerifierTests.cs:130-139 (ATamperedDisclosure_DoesNotVerify)",
        chain, [platform], [platform]));
}
{
    var m = new Mandates("chain_too_long");
    var open = m.Root(platform, m.Open(agent.PublicJwk), "open");
    var middle = m.Hop(agent, open, m.Open(agent.PublicJwk), "middle", terminal: false);
    var chain = Mandates.Chain(open, middle, m.Hop(agent, middle, m.Closed(CheckoutJwt), "hop"));
    negative.Add(await Case(m, "Three tokens: open, an intermediate open hop, a closing hop. The gateway accepts at most two.",
        "CheckoutMandateVerifierTests.cs:141-149 (AChainLongerThanAp2Defines_IsRefused)",
        chain, [platform], [platform, agent]));
}

var keysFixture = new JsonObject
{
    ["description"] = "The fixed TEST keys of every fixture (P-256, ES256). Each private key is SHA-256(\"t07a-test-key/\" + name) "
        + "mod (n-1) + 1, so anyone can derive it: never use one outside tests. public_jwk has the layout of "
        + "MandateKey.cs:18-27 (kid, kty, crv, x, y, alg); private_jwk adds d; thumbprint is RFC 7638.",
    ["keys"] = new JsonArray([.. allKeys.Select(k => (JsonNode)KeyEntry(k))]),
};

var common = new JsonObject
{
    ["iat"] = Mandates.Issued,
    ["exp"] = Mandates.Far,
    ["now"] = Mandates.Now.ToUnixTimeSeconds(),
    ["profile_url"] = Mandates.Profile.ToString(),
    ["salt_rule"] = "salt n of a case = first 16 bytes of SHA-256(case name + \"/\" + n) as 32 lowercase hex digits "
        + "(the Guid \"N\" format of Mandates.cs:22), n counting from 0 in build order",
    ["signature_rule"] = "ECDSA P-256 SHA-256 with RFC 6979 deterministic k, raw r||s, as MandateKey.cs:35-36 lays it out",
};

Write("keys.json", keysFixture);
Write("checkout.json", checkoutFixture);
Write("mandates.json", new JsonObject
{
    ["description"] = "Mandates and chains built the way the .NET test helpers build them, with every intermediate string, "
        + "and the verdict of the real CheckoutMandateVerifier (fake profile publishing inputs.profile_keys, EC-only "
        + "signature verifier, clock fixed at common.now).",
    ["common"] = common.DeepClone(),
    ["cases"] = valid,
});
Write("negatives.json", new JsonObject
{
    ["description"] = "The negative cases of CheckoutMandateVerifierTests.cs that are a matter of bytes, rebuilt with fixed "
        + "keys and salts, each with the verdict of the real CheckoutMandateVerifier.",
    ["common"] = common.DeepClone(),
    ["cases"] = negative,
});
Console.WriteLine($"wrote 4 files to {outDir}");

// ---- helpers ------------------------------------------------------------------------------------------------------

void Write(string name, JsonObject content)
{
    var options = new JsonSerializerOptions
    {
        WriteIndented = true,
        IndentSize = 2,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
    File.WriteAllText(Path.Combine(outDir, name), content.ToJsonString(options) + "\n", new UTF8Encoding(false));
}

async Task<JsonObject> Case(Mandates m, string description, string source, string chain, FixedKey[] profileKeys, FixedKey[] signers)
{
    var profiles = new FakeProfiles();
    profiles.Publish([.. profileKeys.Select(k => k.PublicJwk)]);
    var verifier = new CheckoutMandateVerifier(profiles, new EcOnlyVerifier(), new FixedClock(Mandates.Now));
    var (verified, failure) = await verifier.VerifyAsync(chain, Mandates.Profile, CancellationToken.None);
    var verdict = failure is null
        ? new JsonObject
        {
            ["accepted"] = true,
            ["is_autonomous"] = verified!.IsAutonomous,
            ["closed"] = verified.Closed.DeepClone(),
            ["open_mandates"] = new JsonArray([.. verified.OpenMandates.Select(o => (JsonNode)o.DeepClone())]),
            ["checkout_jwt"] = verified.CheckoutJwt,
        }
        : new JsonObject { ["accepted"] = false, ["code"] = failure.Code, ["message"] = failure.Message };

    return new JsonObject
    {
        ["name"] = m.Name,
        ["description"] = description,
        ["source"] = source,
        ["inputs"] = new JsonObject
        {
            ["signers"] = new JsonArray([.. signers.Select(k => (JsonNode)KeyEntry(k))]),
            ["profile_keys"] = new JsonArray([.. profileKeys.Select(k => (JsonNode)k.PublicJwk.DeepClone())]),
            ["salts"] = new JsonArray([.. m.Salts.Select(s => (JsonNode)s)]),
        },
        ["tokens"] = new JsonArray([.. m.Tokens.Select(t => (JsonNode)t)]),
        ["chain"] = chain,
        ["chain_split"] = new JsonArray([.. SplitChainCopy(chain).Select(s => (JsonNode)s)]),
        ["dotnet_verdict"] = verdict,
    };
}

static JsonObject KeyEntry(FixedKey key) => new()
{
    ["name"] = key.Name,
    ["kid"] = key.KeyId,
    ["thumbprint"] = key.Thumbprint,
    ["public_jwk"] = key.PublicJwk.DeepClone(),
    ["private_jwk"] = key.PrivateJwk.DeepClone(),
};

static JsonObject Without(JsonObject obj, string member)
{
    var copy = (JsonObject)obj.DeepClone();
    copy.Remove(member);
    return copy;
}

static JsonObject Served(JsonObject checkout, string detached)
{
    var copy = (JsonObject)checkout.DeepClone();
    copy["ap2"] = new JsonObject { ["merchant_authorization"] = detached };
    return copy;
}

// SdJwt.SplitChain (SdJwt.cs:55-74) is internal; copied so the fixture shows how the gateway splits each chain.
static string[] SplitChainCopy(string value)
{
    var segments = value.Split("~~");
    for (var i = 0; i < segments.Length - 1; i++)
    {
        var segment = segments[i];
        if (segment.EndsWith('~'))
        {
            continue;
        }

        var tail = segment.Contains('~', StringComparison.Ordinal) ? segment[(segment.LastIndexOf('~') + 1)..] : null;
        if (tail is null || tail.Split('.').Length != 3)
        {
            segments[i] = segment + "~";
        }
    }

    return segments;
}

// ---- types --------------------------------------------------------------------------------------------------------

/// <summary>Mandates.cs, with fixed salts and a trace of every intermediate string.</summary>
sealed class Mandates(string name)
{
    public const long Issued = 1767225600; // Mandates.cs:14
    public const long Far = 4102444800;    // Mandates.cs:15
    public static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(Issued + 100); // Mandates.cs:17
    public static readonly Uri Profile = new("https://agent.test/profile.json"); // CheckoutMandateVerifierTests.cs:10

    public string Name { get; } = name;

    public List<string> Salts { get; } = [];

    public List<JsonObject> Tokens { get; } = [];

    public static string Hash(string value) => Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(value)));

    public string Salt()
    {
        var salt = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Name + "/" + Salts.Count)).AsSpan(0, 16));
        Salts.Add(salt);
        return salt;
    }

    // Mandates.cs:21-22; MandateIssuer.cs:84-85 is the same with a two-member array.
    public string Disclosure(params JsonNode?[] parts) =>
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes(new JsonArray([JsonValue.Create(Salt()), .. parts]).ToJsonString()));

    // Mandates.cs:25-37
    public (JsonObject Content, List<string> Disclosures) Closed(string checkoutJwt, string? checkoutHash = null, long exp = Far)
    {
        var disclosure = Disclosure(JsonValue.Create("checkout_jwt"), JsonValue.Create(checkoutJwt));
        return (new JsonObject
        {
            ["vct"] = "mandate.checkout.1",
            ["_sd"] = new JsonArray(Hash(disclosure)),
            ["checkout_hash"] = checkoutHash ?? Hash(checkoutJwt),
            ["iat"] = Issued,
            ["exp"] = exp,
        }, [disclosure]);
    }

    // Mandates.cs:39-46
    public (JsonObject Content, List<string> Disclosures) Open(JsonObject agentKey, JsonArray? constraints = null, long exp = Far) =>
        (new JsonObject
        {
            ["vct"] = "mandate.checkout.open.1",
            ["constraints"] = constraints ?? [],
            ["cnf"] = new JsonObject { ["jwk"] = agentKey.DeepClone() },
            ["iat"] = Issued,
            ["exp"] = exp,
        }, []);

    // Mandates.cs:49-50
    public string Root(FixedKey platform, (JsonObject Content, List<string> Disclosures) mandate, string label) =>
        Token(platform, new JsonObject { ["alg"] = "ES256", ["typ"] = "dc+sd-jwt", ["kid"] = platform.KeyId }, mandate, [], label, null);

    // Mandates.cs:53-64; aud and nonce as Mandates.cs:59-60.
    public string Hop(
        FixedKey holder, string previous, (JsonObject Content, List<string> Disclosures) mandate, string label,
        bool terminal = true, bool issuerJwtHash = false, string aud = "https://shop.test", string nonce = "n-1")
    {
        var bindingInput = issuerJwtHash ? previous[..previous.IndexOf('~', StringComparison.Ordinal)] : previous;
        var binding = issuerJwtHash
            ? new JsonObject { ["issuer_jwt_hash"] = Hash(bindingInput) }
            : new JsonObject { ["sd_hash"] = Hash(bindingInput) };
        binding["iat"] = Issued;
        binding["aud"] = aud;
        binding["nonce"] = nonce;
        var trace = new JsonObject
        {
            ["claim"] = issuerJwtHash ? "issuer_jwt_hash" : "sd_hash",
            ["input"] = bindingInput,
            ["value"] = Hash(bindingInput),
        };
        return Token(holder, new JsonObject { ["alg"] = "ES256", ["typ"] = terminal ? "kb+sd-jwt" : "kb+sd-jwt+kb" }, mandate, binding, label, trace);
    }

    // Mandates.cs:66-67
    public static string Chain(params string[] tokens) =>
        string.Join("~~", tokens.Select((t, i) => i < tokens.Length - 1 && t.EndsWith('~') ? t[..^1] : t));

    // Mandates.cs:69-83, plus the trace.
    public string Token(
        FixedKey key, JsonObject header, (JsonObject Content, List<string> Disclosures) mandate, JsonObject claims, string label, JsonObject? binding)
    {
        var item = Disclosure(mandate.Content);
        var payload = new JsonObject
        {
            ["delegate_payload"] = new JsonArray(new JsonObject { ["..."] = Hash(item) }),
            ["_sd_alg"] = "sha-256",
        };
        foreach (var (claim, value) in claims)
        {
            payload[claim] = value?.DeepClone();
        }

        var headerText = header.ToJsonString();
        var payloadText = payload.ToJsonString();
        var jwt = key.Jws(header, payload);
        var presentation = jwt + "~" + string.Join("~", [item, .. mandate.Disclosures]) + "~";
        var parts = jwt.Split('.');
        Tokens.Add(new JsonObject
        {
            ["label"] = label,
            ["signer"] = key.Name,
            ["header_text"] = headerText,
            ["payload_text"] = payloadText,
            ["header_b64"] = parts[0],
            ["payload_b64"] = parts[1],
            ["signing_input"] = parts[0] + "." + parts[1],
            ["signature_b64"] = parts[2],
            ["jwt"] = jwt,
            ["content_text"] = mandate.Content.ToJsonString(),
            ["content_disclosure"] = Trace(item),
            ["nested_disclosures"] = new JsonArray([.. mandate.Disclosures.Select(d => (JsonNode)Trace(d))]),
            ["binding"] = binding,
            ["presentation"] = presentation,
            ["presentation_hash"] = Hash(presentation),
            ["issuer_jwt_hash"] = Hash(jwt),
        });
        return presentation;
    }

    private static JsonObject Trace(string disclosure) => new()
    {
        ["disclosure"] = disclosure,
        ["decoded_text"] = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(disclosure)),
        ["digest"] = Hash(disclosure),
    };
}

/// <summary>MandateIssuer.cs (Api.EndToEndTests), with fixed keys, salts, times and nonce.</summary>
static class MandateIssuerCopy
{
    public const string Aud = "https://agents.shop.test"; // MandateIssuer.cs:51
    public const string Nonce = "0f1e2d3c4b5a69788796a5b4c3d2e1f0"; // MandateIssuer.cs:52 uses Guid.NewGuid().ToString("N")

    // MandateIssuer.cs:25-31
    public static string CheckoutJwt(JsonObject checkout, Func<JsonNode, byte[]> canonicalize)
    {
        var detached = checkout["ap2"]!["merchant_authorization"]!.GetValue<string>().Split('.');
        var body = (JsonObject)checkout.DeepClone();
        body.Remove("ap2");
        return detached[0] + "." + Base64Url.EncodeToString(canonicalize(body)) + "." + detached[2];
    }

    // MandateIssuer.cs:33
    public static string HumanPresent(Mandates m, FixedKey platform, string checkoutJwt) => Root(m, platform, Closed(checkoutJwt), "closed");

    // MandateIssuer.cs:35-56. exp of the open mandate: UtcNow + 1 h there, Issued + 3600 here.
    public static string Autonomous(Mandates m, FixedKey platform, FixedKey agent, string checkoutJwt, JsonArray? constraints = null)
    {
        var open = Root(m, platform, new JsonObject
        {
            ["vct"] = "mandate.checkout.open.1",
            ["constraints"] = constraints ?? [],
            ["cnf"] = new JsonObject { ["jwk"] = agent.PublicJwk.DeepClone() },
            ["exp"] = Mandates.Issued + 3600,
        }, "open");
        var hop = m.Hop(agent, open, (Closed(checkoutJwt), []), "hop", aud: Aud, nonce: Nonce);
        return open[..^1] + "~~" + hop;
    }

    // MandateIssuer.cs:64-71. iat: UtcNow there, Issued here; exp: iat + 10 min, as there.
    private static JsonObject Closed(string checkoutJwt) => new()
    {
        ["vct"] = "mandate.checkout.1",
        ["checkout_jwt"] = checkoutJwt,
        ["checkout_hash"] = Mandates.Hash(checkoutJwt),
        ["iat"] = Mandates.Issued,
        ["exp"] = Mandates.Issued + 600,
    };

    // MandateIssuer.cs:73-82
    private static string Root(Mandates m, FixedKey platform, JsonObject mandate, string label) =>
        m.Token(platform, new JsonObject { ["alg"] = "ES256", ["typ"] = "dc+sd-jwt", ["kid"] = platform.KeyId }, (mandate, []), [], label, null);
}

/// <summary>MandateKey.cs with a fixed private key and deterministic (RFC 6979) signatures.</summary>
sealed class FixedKey : IActiveSigningKey
{
    private readonly BigInteger _d;

    public FixedKey(string name, string? keyId)
    {
        Name = name;
        _d = P256.KeyFromName(name);
        var (x, y) = P256.PublicPoint(_d);
        X = Base64Url.EncodeToString(P256.Bytes32(x));
        Y = Base64Url.EncodeToString(P256.Bytes32(y));
        D = Base64Url.EncodeToString(P256.Bytes32(_d));
        Thumbprint = Base64Url.EncodeToString(SHA256.HashData(Encoding.UTF8.GetBytes(
            "{\"crv\":\"P-256\",\"kty\":\"EC\",\"x\":\"" + X + "\",\"y\":\"" + Y + "\"}")));
        KeyId = keyId ?? Thumbprint;
        PublicJwk = new JsonObject
        {
            ["kid"] = KeyId,
            ["kty"] = "EC",
            ["crv"] = "P-256",
            ["x"] = X,
            ["y"] = Y,
            ["alg"] = "ES256",
        };
        PrivateJwk = (JsonObject)PublicJwk.DeepClone();
        PrivateJwk["d"] = D;
    }

    public string Name { get; }

    public string KeyId { get; }

    public string X { get; }

    public string Y { get; }

    public string D { get; }

    public string Thumbprint { get; }

    public JsonObject PublicJwk { get; }

    public JsonObject PrivateJwk { get; }

    public SigningKeyDto Published() =>
        new(KeyId, "ES256", "P-256", X, Y, SigningKeyStatus.Active, DateTimeOffset.UnixEpoch, null, null, null);

    public byte[] Sign(ReadOnlySpan<byte> data)
    {
        var signature = P256.Sign(_d, data);
        using var check = ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = Base64Url.DecodeFromChars(X), Y = Base64Url.DecodeFromChars(Y) },
        });
        if (!check.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
        {
            throw new InvalidOperationException("deterministic signature does not verify");
        }

        return signature;
    }

    // MandateKey.cs:39-43
    public string Jws(JsonObject header, JsonObject payload)
    {
        var input = B64(header.ToJsonString()) + "." + B64(payload.ToJsonString());
        return input + "." + Base64Url.EncodeToString(Sign(Encoding.ASCII.GetBytes(input)));
    }

    private static string B64(string text) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes(text));
}

/// <summary>P-256 arithmetic and ECDSA with RFC 6979 deterministic nonces; checked against RFC 6979 A.2.5.</summary>
static class P256
{
    private static readonly BigInteger P = Hex("FFFFFFFF00000001000000000000000000000000FFFFFFFFFFFFFFFFFFFFFFFF");
    private static readonly BigInteger A = P - 3;
    private static readonly BigInteger N = Hex("FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551");
    private static readonly (BigInteger X, BigInteger Y) G = (
        Hex("6B17D1F2E12C4247F8BCE6E563A440F277037D812DEB33A0F4A13945D898C296"),
        Hex("4FE342E2FE1A7F9B8EE7EB4A7C0F9E162BCE33576B315ECECBB6406837BF51F5"));

    public static BigInteger KeyFromName(string name) =>
        Mod(Int(SHA256.HashData(Encoding.UTF8.GetBytes("t07a-test-key/" + name))), N - 1) + 1;

    public static (BigInteger X, BigInteger Y) PublicPoint(BigInteger d) => Mul(d, G);

    public static byte[] Bytes32(BigInteger value)
    {
        var bytes = value.ToByteArray(isUnsigned: true, isBigEndian: true);
        var padded = new byte[32];
        bytes.CopyTo(padded, 32 - bytes.Length);
        return padded;
    }

    public static byte[] Sign(BigInteger d, ReadOnlySpan<byte> data)
    {
        var h1 = SHA256.HashData(data);
        var z = Int(h1);
        var x = Bytes32(d);
        var h1Octets = Bytes32(Mod(z, N));
        var v = Enumerable.Repeat((byte)1, 32).ToArray();
        var k = new byte[32];
        k = HMACSHA256.HashData(k, Cat(v, [0], x, h1Octets));
        v = HMACSHA256.HashData(k, v);
        k = HMACSHA256.HashData(k, Cat(v, [1], x, h1Octets));
        v = HMACSHA256.HashData(k, v);
        while (true)
        {
            v = HMACSHA256.HashData(k, v);
            var candidate = Int(v);
            if (candidate >= 1 && candidate < N)
            {
                var r = Mod(Mul(candidate, G).X, N);
                var s = Mod(Inv(candidate, N) * (z + r * d), N);
                if (r != 0 && s != 0)
                {
                    return [.. Bytes32(r), .. Bytes32(s)];
                }
            }

            k = HMACSHA256.HashData(k, Cat(v, [0]));
            v = HMACSHA256.HashData(k, v);
        }
    }

    public static void SelfTest()
    {
        var d = Hex("C9AFA9D845BA75166B5C215767B1D6934E50C3DB36E89B127B8A622B120F6721");
        var signature = Convert.ToHexString(Sign(d, Encoding.ASCII.GetBytes("sample")));
        const string expected = "EFD48B2AACB6A8FD1140DD9CD45E81D69D2C877B56AAF991C34D0EA84EAF3716"
            + "F7CB1C942D657C41D436C7A1B6E29F65F3E900DBB9AFF4064DC4AB2F843ACDA8";
        var (qx, _) = PublicPoint(d);
        if (signature != expected || Convert.ToHexString(Bytes32(qx)) != "60FED4BA255A9D31C961EB74C6356D68C049B8923B61FA6CE669622E60F29FB6")
        {
            throw new InvalidOperationException("RFC 6979 A.2.5 self-test failed");
        }
    }

    private static byte[] Cat(params byte[][] parts) => [.. parts.SelectMany(p => p)];

    private static BigInteger Hex(string hex) => BigInteger.Parse("0" + hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    private static BigInteger Int(ReadOnlySpan<byte> bytes) => new(bytes, isUnsigned: true, isBigEndian: true);

    private static BigInteger Mod(BigInteger a, BigInteger m)
    {
        var r = a % m;
        return r.Sign < 0 ? r + m : r;
    }

    private static BigInteger Inv(BigInteger a, BigInteger m) => BigInteger.ModPow(Mod(a, m), m - 2, m);

    private static (BigInteger X, BigInteger Y)? Add((BigInteger X, BigInteger Y)? p1, (BigInteger X, BigInteger Y)? p2)
    {
        if (p1 is not { } a)
        {
            return p2;
        }

        if (p2 is not { } b)
        {
            return p1;
        }

        BigInteger lambda;
        if (a.X == b.X)
        {
            if (Mod(a.Y + b.Y, P) == 0)
            {
                return null;
            }

            lambda = Mod((3 * a.X * a.X + A) * Inv(2 * a.Y, P), P);
        }
        else
        {
            lambda = Mod((b.Y - a.Y) * Inv(b.X - a.X, P), P);
        }

        var x = Mod(lambda * lambda - a.X - b.X, P);
        var y = Mod(lambda * (a.X - x) - a.Y, P);
        return (x, y);
    }

    private static (BigInteger X, BigInteger Y) Mul(BigInteger k, (BigInteger X, BigInteger Y) point)
    {
        (BigInteger X, BigInteger Y)? result = null;
        (BigInteger X, BigInteger Y)? addend = point;
        while (k > 0)
        {
            if (!k.IsEven)
            {
                result = Add(result, addend);
            }

            addend = Add(addend, addend);
            k >>= 1;
        }

        return result ?? throw new InvalidOperationException("point at infinity");
    }
}

/// <summary>EcOnlyVerifier.cs:9-26 (Application.UnitTests).</summary>
sealed class EcOnlyVerifier : IJwkSignatureVerifier
{
    public JwkVerification Verify(JsonObject jwk, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
    {
        if ((string?)jwk["crv"] != "P-256")
        {
            return JwkVerification.Unsupported;
        }

        using var key = ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = Base64Url.DecodeFromChars((string)jwk["x"]!), Y = Base64Url.DecodeFromChars((string)jwk["y"]!) },
        });
        return key.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)
            ? JwkVerification.Valid
            : JwkVerification.Invalid;
    }
}

/// <summary>FakeProfiles.cs:8-44 (Application.UnitTests), without the later-publish part.</summary>
sealed class FakeProfiles : IPlatformProfileFetcher
{
    private JsonObject _cached = Profile();

    public void Publish(params JsonObject[] keys) => _cached = Profile(keys);

    public Task<Result<JsonNode>> FetchAsync(Uri profileUrl, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success<JsonNode>(_cached.DeepClone()));

    public Task<Result<JsonNode>> RefreshAsync(Uri profileUrl, CancellationToken cancellationToken) => FetchAsync(profileUrl, cancellationToken);

    private static JsonObject Profile(params JsonObject[] keys) => new()
    {
        ["ucp"] = new JsonObject { ["version"] = "2026-08-25" },
        ["keys"] = new JsonArray([.. keys.Select(k => (JsonNode)k.DeepClone())]),
    };
}

/// <summary>FixedClock.cs (Application.UnitTests).</summary>
sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

/// <summary>The gateway's active key, as the Moq setup of MerchantAuthorizationTests.cs:21-22 returns it.</summary>
sealed class FixedKeyProvider(IActiveSigningKey key) : ISigningKeyProvider
{
    public Task<IActiveSigningKey?> GetActiveAsync(CancellationToken cancellationToken) => Task.FromResult<IActiveSigningKey?>(key);

    public void Reset()
    {
    }
}

/// <summary>The gateway's published keys, as the Moq setup of MerchantAuthorizationTests.cs:23-24 returns them.</summary>
sealed class PublishedKeys(IReadOnlyList<SigningKeyDto> keys) : ISigningKeyReadService
{
    public Task<IReadOnlyList<SigningKeyDto>> ListAsync(CancellationToken cancellationToken) => Task.FromResult(keys);
}
