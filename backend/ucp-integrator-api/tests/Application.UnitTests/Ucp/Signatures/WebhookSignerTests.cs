using System.Security.Cryptography;
using System.Text;
using Moq;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Ucp.Http;
using UcpIntegrator.Application.Ucp.Signatures;

namespace UcpIntegrator.Application.UnitTests.Ucp.Signatures;

public sealed class WebhookSignerTests : IDisposable
{
    private static readonly Uri Url = new("https://Agent.Example/webhooks/orders?partner=1");
    private static readonly DateTimeOffset OccurredAt = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid WebhookId = Guid.Parse("0193a0b4-0000-7000-8000-000000000001");
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    private WebhookSigner Signer(bool withKey = true)
    {
        var keys = new Mock<ISigningKeyProvider>();
        keys.Setup(k => k.GetActiveAsync(It.IsAny<CancellationToken>())).ReturnsAsync(withKey ? new EcKey(_key) : null);
        return new WebhookSigner(keys.Object, TimeProvider.System);
    }

    [Fact]
    public async Task Sign_CarriesTheEventIdentityAndAVerifiableSignature()
    {
        var body = Encoding.UTF8.GetBytes("""{"id":"1001"}""");

        var headers = await Signer().SignAsync(Url, body, "https://gw.example/.well-known/ucp", WebhookId, OccurredAt, CancellationToken.None);

        headers.Should().NotBeNull();
        headers!["Webhook-Id"].Should().Be(WebhookId.ToString());
        headers["Webhook-Timestamp"].Should().Be(OccurredAt.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture));
        headers["UCP-Agent"].Should().Be("profile=\"https://gw.example/.well-known/ucp\"");
        headers["Content-Digest"].Should().Be(ContentDigest.Compute(body));
        headers["Signature-Input"].Should().StartWith(
            "sig1=(\"@method\" \"@authority\" \"@path\" \"content-digest\" \"content-type\" \"ucp-agent\" \"webhook-id\" \"webhook-timestamp\")");
        headers["Signature-Input"].Should().Contain("keyid=\"gw-key-1\"");

        Verify(headers, body).Should().BeTrue();
    }

    [Fact]
    public async Task Sign_ATamperedBody_NoLongerVerifies()
    {
        var headers = await Signer().SignAsync(Url, "{}"u8.ToArray(), "https://gw.example/.well-known/ucp", WebhookId, OccurredAt, CancellationToken.None);
        var tampered = new Dictionary<string, string>(headers!, StringComparer.OrdinalIgnoreCase)
        {
            ["Content-Digest"] = ContentDigest.Compute("{\"x\":1}"u8),
        };

        Verify(tampered, "{\"x\":1}"u8.ToArray()).Should().BeFalse();
    }

    [Fact]
    public async Task Sign_WithoutAnActiveKey_SignsNothing()
    {
        var headers = await Signer(withKey: false).SignAsync(Url, "{}"u8.ToArray(), "https://gw.example/.well-known/ucp", WebhookId, OccurredAt, CancellationToken.None);

        headers.Should().BeNull();
    }

    public void Dispose() => _key.Dispose();

    private sealed class EcKey(ECDsa key) : IActiveSigningKey
    {
        public string KeyId => "gw-key-1";

        public byte[] Sign(ReadOnlySpan<byte> data) => key.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    }

    private bool Verify(IReadOnlyDictionary<string, string> headers, byte[] body)
    {
        StructuredFields.TryParseDictionary(headers["Signature-Input"], out var inputs).Should().BeTrue();
        StructuredFields.TryParseDictionary(headers["Signature"], out var signatures).Should().BeTrue();
        var message = new HttpMessageView
        {
            Method = "POST",
            Scheme = Url.Scheme,
            Authority = Url.Authority.ToLowerInvariant(),
            Path = Url.AbsolutePath,
            Query = Url.Query[1..],
            Headers = headers.ToDictionary(h => h.Key, IReadOnlyList<string> (h) => [h.Value], StringComparer.OrdinalIgnoreCase),
            Body = body,
        };
        SignatureBase.TryBuild(message, inputs["sig1"], out var signatureBase, out _).Should().BeTrue();
        return _key.VerifyData(
            Encoding.ASCII.GetBytes(signatureBase), (byte[])signatures["sig1"].Value, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    }
}
