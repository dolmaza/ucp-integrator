using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace UcpIntegrator.Api.EndToEndTests.Ucp;

/// <summary>
/// An agent platform's mandate keys, issuing AP2 v0.2 checkout mandates as SD-JWTs: closed ones for a buyer who is
/// present, open-then-closed chains for an agent acting alone (the AP2 SDK's layout).
/// </summary>
public sealed class MandateIssuer : IDisposable
{
    private readonly ECDsa _platform = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly ECDsa _agent = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public MandateIssuer(string keyId) => PlatformJwk = Public(_platform, keyId);

    public JsonObject PlatformJwk { get; }

    /// <summary>
    /// The checkout JWT a mandate approves: the business's detached <c>merchant_authorization</c> with the checkout,
    /// minus <c>ap2</c>, attached in JCS form.
    /// </summary>
    public static string CheckoutJwt(JsonObject checkout, Func<JsonNode, byte[]> canonicalize)
    {
        var detached = checkout["ap2"]!["merchant_authorization"]!.GetValue<string>().Split('.');
        var body = (JsonObject)checkout.DeepClone();
        body.Remove("ap2");
        return detached[0] + "." + Base64Url.EncodeToString(canonicalize(body)) + "." + detached[2];
    }

    public string HumanPresent(string checkoutJwt) => Root(Closed(checkoutJwt));

    /// <param name="audience">Whom the closing hop is made out to; the gateway's public URL unless a test says otherwise.</param>
    public string Autonomous(string checkoutJwt, JsonArray? constraints = null, string audience = "https://agents.shop.test")
    {
        var open = Root(new JsonObject
        {
            ["vct"] = "mandate.checkout.open.1",
            ["constraints"] = constraints ?? [],
            ["cnf"] = new JsonObject { ["jwk"] = Public(_agent, "agent") },
            ["exp"] = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds(),
        });
        var item = Disclosure(Closed(checkoutJwt));
        var payload = new JsonObject
        {
            ["delegate_payload"] = new JsonArray(new JsonObject { ["..."] = Hash(item) }),
            ["_sd_alg"] = "sha-256",
            ["sd_hash"] = Hash(open),
            ["iat"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ["aud"] = audience,
            ["nonce"] = Guid.NewGuid().ToString("N"),
        };
        var hop = Jws(_agent, new JsonObject { ["alg"] = "ES256", ["typ"] = "kb+sd-jwt" }, payload) + "~" + item + "~";
        return open[..^1] + "~~" + hop;
    }

    /// <summary>
    /// What a buyer would have allowed in advance for <paramref name="checkout"/>: this business, and exactly its items.
    /// A saved card pays only under an open mandate that says both.
    /// </summary>
    public static JsonArray ConstraintsFor(JsonObject checkout) =>
    [
        new JsonObject
        {
            ["type"] = "checkout.allowed_merchants",
            ["allowed"] = new JsonArray(new JsonObject { ["id"] = "agents.shop.test", ["name"] = "Test shop" }),
        },
        new JsonObject
        {
            ["type"] = "checkout.line_items",
            ["items"] = new JsonArray([.. checkout["line_items"]!.AsArray().Select((line, i) => (JsonNode)new JsonObject
            {
                ["id"] = $"req-{i}",
                ["acceptable_items"] = new JsonArray(new JsonObject { ["id"] = line!["item"]!["id"]!.DeepClone(), ["title"] = "Item" }),
                ["quantity"] = line["quantity"]!.DeepClone(),
            })]),
        },
    ];

    public void Dispose()
    {
        _platform.Dispose();
        _agent.Dispose();
    }

    private static JsonObject Closed(string checkoutJwt) => new()
    {
        ["vct"] = "mandate.checkout.1",
        ["checkout_jwt"] = checkoutJwt,
        ["checkout_hash"] = Hash(checkoutJwt),
        ["iat"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        ["exp"] = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds(),
    };

    private string Root(JsonObject mandate)
    {
        var item = Disclosure(mandate);
        var payload = new JsonObject
        {
            ["delegate_payload"] = new JsonArray(new JsonObject { ["..."] = Hash(item) }),
            ["_sd_alg"] = "sha-256",
        };
        return Jws(_platform, new JsonObject { ["alg"] = "ES256", ["typ"] = "dc+sd-jwt", ["kid"] = (string)PlatformJwk["kid"]! }, payload) + "~" + item + "~";
    }

    private static string Disclosure(JsonNode value) =>
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes(new JsonArray(Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16)), value.DeepClone()).ToJsonString()));

    private static string Hash(string value) => Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(value)));

    private static string Jws(ECDsa key, JsonObject header, JsonObject payload)
    {
        var input = Base64Url.EncodeToString(Encoding.UTF8.GetBytes(header.ToJsonString())) + "."
                    + Base64Url.EncodeToString(Encoding.UTF8.GetBytes(payload.ToJsonString()));
        var signature = key.SignData(Encoding.ASCII.GetBytes(input), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return input + "." + Base64Url.EncodeToString(signature);
    }

    private static JsonObject Public(ECDsa key, string keyId)
    {
        var point = key.ExportParameters(false).Q;
        return new JsonObject
        {
            ["kid"] = keyId,
            ["kty"] = "EC",
            ["crv"] = "P-256",
            ["x"] = Base64Url.EncodeToString(point.X),
            ["y"] = Base64Url.EncodeToString(point.Y),
            ["alg"] = "ES256",
        };
    }
}
