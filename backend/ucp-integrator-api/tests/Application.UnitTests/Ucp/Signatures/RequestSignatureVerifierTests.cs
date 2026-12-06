using System.Text;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Signatures;

namespace UcpIntegrator.Application.UnitTests.Ucp.Signatures;

public sealed class RequestSignatureVerifierTests : IDisposable
{
    private static readonly Uri ProfileUrl = new("https://agent.example/.well-known/ucp");
    private static readonly string[] FullCoverage = ["@method", "@authority", "@path", "content-digest", "content-type", "ucp-agent"];

    private readonly TestSigner _signer = new();
    private readonly FakeProfiles _profiles = new();
    private readonly RequestSignatureVerifier _verifier;

    public RequestSignatureVerifierTests()
    {
        _profiles.Publish(_signer.Jwk);
        _verifier = new RequestSignatureVerifier(_profiles, new EcOnlyVerifier(), TimeProvider.System, Options.Create(new UcpOptions()));
    }

    public void Dispose() => _signer.Dispose();

    [Fact]
    public async Task Unsigned_IsReportedAsSuch() =>
        (await _verifier.VerifyAsync(Post(), ProfileUrl, default)).Outcome.Should().Be(SignatureOutcome.NotSigned);

    [Fact]
    public async Task ASignatureOverTheRequiredComponents_Verifies()
    {
        var result = await _verifier.VerifyAsync(_signer.Sign(Post(), FullCoverage), ProfileUrl, default);

        result.Outcome.Should().Be(SignatureOutcome.Verified);
        result.KeyId.Should().Be(_signer.KeyId);
    }

    [Fact]
    public async Task ATamperedTarget_DoesNotVerify()
    {
        var signed = _signer.Sign(Post(), FullCoverage) with { Path = "/ucp/v1/carts" };

        (await _verifier.VerifyAsync(signed, ProfileUrl, default)).Error!.Code.Should().Be(UcpErrorCodes.SignatureInvalid);
    }

    [Theory]
    [InlineData("content-digest")]
    [InlineData("ucp-agent")]
    [InlineData("@path")]
    public async Task ASignatureLeavingOutARequiredComponent_IsRefused(string left)
    {
        var signed = _signer.Sign(Post(), FullCoverage.Where(c => c != left));

        var result = await _verifier.VerifyAsync(signed, ProfileUrl, default);

        result.Error!.Code.Should().Be(UcpErrorCodes.SignatureInvalid);
        result.Error.Message.Should().Contain(left);
    }

    [Fact]
    public async Task AnIdempotencyKey_MustBeCovered()
    {
        var request = Post(("Idempotency-Key", "abc"));

        (await _verifier.VerifyAsync(_signer.Sign(request, FullCoverage), ProfileUrl, default)).Error!.Message.Should().Contain("idempotency-key");
        (await _verifier.VerifyAsync(_signer.Sign(request, [.. FullCoverage, "idempotency-key"]), ProfileUrl, default))
            .Outcome.Should().Be(SignatureOutcome.Verified);
    }

    [Fact]
    public async Task AStaleSignature_IsRefused()
    {
        var signed = _signer.Sign(Post(), FullCoverage, p => p["created"] = DateTimeOffset.UtcNow.AddMinutes(-10).ToUnixTimeSeconds());

        (await _verifier.VerifyAsync(signed, ProfileUrl, default)).Error!.Message.Should().Contain("older than");
    }

    [Fact]
    public async Task ASignatureWithoutCreated_IsAccepted_AsUcpSignsByDefault()
    {
        // UCP makes created optional (signatures.md, Replay Protection); the signed Idempotency-Key stops replays.
        var signed = _signer.Sign(Post(), FullCoverage, p => p.Remove("created"));

        (await _verifier.VerifyAsync(signed, ProfileUrl, default)).Outcome.Should().Be(SignatureOutcome.Verified);
    }

    [Fact]
    public async Task ASignatureWithoutCreated_IsStillHeldToItsExpires()
    {
        var signed = _signer.Sign(Post(), FullCoverage, p =>
        {
            p.Remove("created");
            p["expires"] = DateTimeOffset.UtcNow.AddMinutes(-10).ToUnixTimeSeconds();
        });

        (await _verifier.VerifyAsync(signed, ProfileUrl, default)).Error!.Message.Should().Contain("expired");
    }

    [Fact]
    public async Task WebBotAuth_StillNeedsCreatedAndExpires()
    {
        var withAgent = Post(("Signature-Agent", "sig1=\"https://agent.example/.well-known/ucp\";type=jwks_uri"));
        string[] coverage = [.. FullCoverage, "\"signature-agent\";key=\"sig1\""];

        var undated = _signer.Sign(withAgent, coverage, p =>
        {
            p.Remove("created");
            p["expires"] = DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds();
            p["tag"] = "web-bot-auth";
        });
        var unbounded = _signer.Sign(withAgent, coverage, p => p["tag"] = "web-bot-auth");

        (await _verifier.VerifyAsync(undated, ProfileUrl, default)).Error!.Message.Should().Contain("created and expires");
        (await _verifier.VerifyAsync(unbounded, ProfileUrl, default)).Error!.Message.Should().Contain("created and expires");
    }

    [Fact]
    public async Task WebBotAuth_NeedsSignatureAgent_CoveredByItsOwnMember()
    {
        static void Wba(OrderedDictionary<string, object> p)
        {
            p["expires"] = DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds();
            p["tag"] = "web-bot-auth";
        }

        var withAgent = Post(("Signature-Agent", "sig1=\"https://agent.example/.well-known/ucp\";type=jwks_uri"));

        (await _verifier.VerifyAsync(_signer.Sign(Post(), FullCoverage, Wba), ProfileUrl, default))
            .Error!.Message.Should().Contain("signature-agent", "a Web Bot Auth request must name its agent");
        (await _verifier.VerifyAsync(_signer.Sign(withAgent, [.. FullCoverage, "signature-agent"], Wba), ProfileUrl, default))
            .Error!.Message.Should().Contain("key=\"sig1\"", "the whole header is not the member this signature vouches for");
    }

    [Fact]
    public async Task AnUnknownKid_RefreshesTheProfileOnce_ThenFails()
    {
        using var stranger = new TestSigner("not-published");

        var result = await _verifier.VerifyAsync(stranger.Sign(Post(), FullCoverage), ProfileUrl, default);

        result.Error!.Code.Should().Be(UcpErrorCodes.KeyNotFound);
        _profiles.Refreshes.Should().Be(1);
    }

    [Fact]
    public async Task AKeyRotatedInSinceTheProfileWasCached_IsFoundByTheRefresh()
    {
        using var rotated = new TestSigner();
        _profiles.PublishLater(_signer.Jwk, rotated.Jwk);

        (await _verifier.VerifyAsync(rotated.Sign(Post(), FullCoverage), ProfileUrl, default)).Outcome.Should().Be(SignatureOutcome.Verified);
    }

    [Fact]
    public async Task AnUnsupportedKeyType_IsReported()
    {
        _signer.Jwk["crv"] = "P-521";
        _profiles.Publish(_signer.Jwk);

        (await _verifier.VerifyAsync(_signer.Sign(Post(), FullCoverage), ProfileUrl, default)).Error!.Code.Should().Be(UcpErrorCodes.AlgorithmUnsupported);
    }

    [Fact]
    public async Task WebBotAuth_NeedsTheThumbprintAsKid()
    {
        using var named = new TestSigner("friendly-name");
        _profiles.Publish(_signer.Jwk, named.Jwk);
        void Wba(OrderedDictionary<string, object> p)
        {
            p["expires"] = DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds();
            p["tag"] = "web-bot-auth";
        }

        var request = Post(("Signature-Agent", "sig1=\"https://agent.example/.well-known/ucp\";type=jwks_uri"));
        string[] coverage = [.. FullCoverage, "\"signature-agent\";key=\"sig1\""];

        (await _verifier.VerifyAsync(_signer.Sign(request, coverage, Wba), ProfileUrl, default)).Outcome.Should().Be(SignatureOutcome.Verified);
        (await _verifier.VerifyAsync(named.Sign(request, coverage, Wba), ProfileUrl, default)).Error!.Message.Should().Contain("thumbprint");
        (await _verifier.VerifyAsync(_signer.Sign(request, FullCoverage, Wba), ProfileUrl, default)).Error!.Message.Should().Contain("signature-agent");
    }

    [Fact]
    public async Task OneGoodSignatureAmongSeveral_Suffices()
    {
        using var stranger = new TestSigner("not-published");
        var bad = stranger.Sign(Post(), FullCoverage, label: "a");
        var good = _signer.Sign(Post(), FullCoverage, label: "b");
        var both = bad with
        {
            Headers = new Dictionary<string, IReadOnlyList<string>>(bad.Headers, StringComparer.OrdinalIgnoreCase)
            {
                ["Signature-Input"] = [bad.Header("Signature-Input")!, good.Header("Signature-Input")!],
                ["Signature"] = [bad.Header("Signature")!, good.Header("Signature")!],
            },
        };

        (await _verifier.VerifyAsync(both, ProfileUrl, default)).Outcome.Should().Be(SignatureOutcome.Verified);
    }

    private static HttpMessageView Post(params (string Name, string Value)[] extra)
    {
        var body = Encoding.UTF8.GetBytes("{\"line_items\":[]}");
        var headers = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["Content-Type"] = ["application/json"],
            ["Content-Digest"] = [ContentDigest.Compute(body)],
            ["UCP-Agent"] = [$"profile=\"{ProfileUrl}\""],
        };
        foreach (var (name, value) in extra)
        {
            headers[name] = [value];
        }

        return new HttpMessageView
        {
            Method = "POST",
            Scheme = "https",
            Authority = "shop.example",
            Path = "/ucp/v1/checkout-sessions",
            Headers = headers,
            Body = body,
        };
    }
}
