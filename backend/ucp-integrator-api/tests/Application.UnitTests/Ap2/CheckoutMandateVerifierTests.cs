using System.Text.Json.Nodes;
using UcpIntegrator.Application.Ap2;
using UcpIntegrator.Application.UnitTests.Ucp.Signatures;

namespace UcpIntegrator.Application.UnitTests.Ap2;

public sealed class CheckoutMandateVerifierTests : IDisposable
{
    private const string CheckoutJwt = "eyJhbGciOiJFUzI1NiJ9.eyJpZCI6ImNoa18xIn0.c2ln";
    private static readonly Uri Profile = new("https://agent.test/profile.json");
    private static readonly string[] Hosts = ["shop.test", "agents.shop.test"];

    private readonly MandateKey _platform = new("platform_2026");
    private readonly MandateKey _agent = new("agent_key");
    private readonly FakeProfiles _profiles = new();
    private readonly FixedClock _clock = new(Mandates.Now);
    private readonly CheckoutMandateVerifier _verifier;

    public CheckoutMandateVerifierTests()
    {
        _profiles.Publish(_platform.PublicJwk);
        _verifier = new CheckoutMandateVerifier(_profiles, new EcOnlyVerifier(), _clock);
    }

    [Fact]
    public async Task HumanPresent_ASingleClosedMandateFromThePlatformKey_Verifies()
    {
        var mandate = Mandates.Root(_platform, Mandates.Closed(CheckoutJwt));

        var (verified, failure) = await _verifier.VerifyAsync(mandate, Profile, Hosts, CancellationToken.None);

        failure.Should().BeNull();
        verified!.CheckoutJwt.Should().Be(CheckoutJwt);
        verified.IsAutonomous.Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Autonomous_AnOpenMandateClosedByTheAgent_Verifies(bool issuerJwtHash)
    {
        var open = Mandates.Root(_platform, Mandates.Open(_agent.PublicJwk));
        var mandate = Mandates.Chain(open, Mandates.Hop(_agent, open, Mandates.Closed(CheckoutJwt), issuerJwtHash: issuerJwtHash));

        var (verified, failure) = await _verifier.VerifyAsync(mandate, Profile, Hosts, CancellationToken.None);

        failure.Should().BeNull();
        verified!.IsAutonomous.Should().BeTrue();
        verified.OpenMandates.Single()["vct"]!.GetValue<string>().Should().Be("mandate.checkout.open.1");
        verified.CheckoutJwt.Should().Be(CheckoutJwt);
    }

    [Fact]
    public async Task AKeyThePlatformDoesNotPublish_IsAgentMissingKey()
    {
        using var stranger = new MandateKey("platform_2026");
        var mandate = Mandates.Root(stranger, Mandates.Closed(CheckoutJwt));
        using var other = new MandateKey("unknown");

        (await _verifier.VerifyAsync(Mandates.Root(other, Mandates.Closed(CheckoutJwt)), Profile, Hosts, CancellationToken.None))
            .Failure!.Code.Should().Be(Ap2ErrorCodes.AgentMissingKey);
        (await _verifier.VerifyAsync(mandate, Profile, Hosts, CancellationToken.None)).Failure!.Code.Should().Be(Ap2ErrorCodes.MandateInvalidSignature);
    }

    [Fact]
    public async Task AHopNotSignedByTheConfirmedKey_IsInvalid()
    {
        using var impostor = new MandateKey("agent_key");
        var open = Mandates.Root(_platform, Mandates.Open(_agent.PublicJwk));
        var mandate = Mandates.Chain(open, Mandates.Hop(impostor, open, Mandates.Closed(CheckoutJwt)));

        (await _verifier.VerifyAsync(mandate, Profile, Hosts, CancellationToken.None)).Failure!.Code.Should().Be(Ap2ErrorCodes.MandateInvalidSignature);
    }

    [Fact]
    public async Task AHopBoundToAnotherMandate_IsInvalid()
    {
        var open = Mandates.Root(_platform, Mandates.Open(_agent.PublicJwk));
        var otherOpen = Mandates.Root(_platform, Mandates.Open(_agent.PublicJwk));
        var mandate = Mandates.Chain(open, Mandates.Hop(_agent, otherOpen, Mandates.Closed(CheckoutJwt)));

        var failure = (await _verifier.VerifyAsync(mandate, Profile, Hosts, CancellationToken.None)).Failure!;

        failure.Code.Should().Be(Ap2ErrorCodes.MandateInvalidSignature);
        failure.Message.Should().Contain("not bound");
    }

    [Theory]
    [InlineData(null, "n-1")]
    [InlineData("https://shop.test", null)]
    [InlineData("", "n-1")]
    [InlineData("https://shop.test", "")]
    public async Task AHopWithoutAudienceOrNonce_IsInvalid(string? aud, string? nonce)
    {
        // Security review M14: a delegated hop is a Key Binding JWT, which must carry both (RFC 9901 §4.3).
        var open = Mandates.Root(_platform, Mandates.Open(_agent.PublicJwk));
        var mandate = Mandates.Chain(open, Mandates.Hop(_agent, open, Mandates.Closed(CheckoutJwt), aud: aud, nonce: nonce));

        (await _verifier.VerifyAsync(mandate, Profile, Hosts, CancellationToken.None)).Failure!.Code.Should().Be(Ap2ErrorCodes.MandateInvalidSignature);
    }

    [Theory]
    [InlineData("https://shop.test", true)]
    [InlineData("https://agents.shop.test/", true)]
    [InlineData("SHOP.test", true)]
    [InlineData("https://other.test", false)]
    [InlineData("https://shop.test.evil.example", false)]
    [InlineData("merchant", false)]
    public async Task TheClosingHop_MustBeMadeOutToThisBusiness(string aud, bool accepted)
    {
        var open = Mandates.Root(_platform, Mandates.Open(_agent.PublicJwk));
        var mandate = Mandates.Chain(open, Mandates.Hop(_agent, open, Mandates.Closed(CheckoutJwt), aud: aud));

        var (_, failure) = await _verifier.VerifyAsync(mandate, Profile, Hosts, CancellationToken.None);

        (failure?.Code).Should().Be(accepted ? null : Ap2ErrorCodes.MandateScopeMismatch);
    }

    [Fact]
    public async Task AKeyBindingJwtAfterADelegatedHop_IsRefused()
    {
        // The hop is `kb+sd-jwt`: nothing may follow it. Before, a `cnf` beside its delegate payload was taken for
        // the mandate's and a trailing Key Binding JWT verified with it.
        using var extra = new MandateKey("extra");
        var open = Mandates.Root(_platform, Mandates.Open(_agent.PublicJwk));
        var hop = Mandates.Hop(_agent, open, Mandates.Closed(CheckoutJwt), cnfBesideThePayload: extra.PublicJwk);
        var mandate = Mandates.Chain(open, Mandates.WithKeyBinding(hop, extra));

        (await _verifier.VerifyAsync(mandate, Profile, Hosts, CancellationToken.None)).Failure!.Code.Should().Be(Ap2ErrorCodes.MandateInvalidSignature);
    }

    [Fact]
    public async Task AnOpenMandatesKey_IsReadFromItsDelegatePayloadOnly()
    {
        // The open mandate names no key; a `cnf` beside its delegate payload does not make the agent its holder.
        var content = Mandates.Open(_agent.PublicJwk);
        content.Content.Remove("cnf");
        var open = Mandates.Root(_platform, content, cnfBesideThePayload: _agent.PublicJwk);
        var mandate = Mandates.Chain(open, Mandates.Hop(_agent, open, Mandates.Closed(CheckoutJwt)));

        var (_, failure) = await _verifier.VerifyAsync(mandate, Profile, Hosts, CancellationToken.None);

        failure!.Code.Should().Be(Ap2ErrorCodes.MandateInvalidSignature);
        failure.Message.Should().Contain("cnf.jwk");
    }

    [Fact]
    public async Task ASingleMandateWithAKeyBindingJwt_NeedsItsAudienceAndNonce()
    {
        var closed = Mandates.Closed(CheckoutJwt);
        closed.Content["cnf"] = new JsonObject { ["jwk"] = _agent.PublicJwk.DeepClone() };
        var root = Mandates.Root(_platform, closed);

        (await _verifier.VerifyAsync(Mandates.WithKeyBinding(root, _agent), Profile, Hosts, CancellationToken.None)).Failure.Should().BeNull();

        // Security review M1: bound to a holder's key, it is not accepted from someone who does not prove to hold it.
        (await _verifier.VerifyAsync(root, Profile, Hosts, CancellationToken.None)).Failure!.Message.Should().Contain("Key Binding JWT");
        (await _verifier.VerifyAsync(Mandates.WithKeyBinding(root, _agent, nonce: null), Profile, Hosts, CancellationToken.None))
            .Failure!.Code.Should().Be(Ap2ErrorCodes.MandateInvalidSignature);
        (await _verifier.VerifyAsync(Mandates.WithKeyBinding(root, _agent, aud: "https://other.test"), Profile, Hosts, CancellationToken.None))
            .Failure!.Code.Should().Be(Ap2ErrorCodes.MandateScopeMismatch);
    }

    [Fact]
    public async Task AnIntermediateTypeAtTheEnd_IsInvalid()
    {
        var open = Mandates.Root(_platform, Mandates.Open(_agent.PublicJwk));
        var mandate = Mandates.Chain(open, Mandates.Hop(_agent, open, Mandates.Closed(CheckoutJwt), terminal: false));

        (await _verifier.VerifyAsync(mandate, Profile, Hosts, CancellationToken.None)).Failure!.Code.Should().Be(Ap2ErrorCodes.MandateInvalidSignature);
    }

    [Fact]
    public async Task AnExpiredOpenMandate_IsExpired()
    {
        var open = Mandates.Root(_platform, Mandates.Open(_agent.PublicJwk, exp: Mandates.Issued + 10));
        var mandate = Mandates.Chain(open, Mandates.Hop(_agent, open, Mandates.Closed(CheckoutJwt)));
        _clock.Now = Mandates.Now.AddMinutes(10);

        (await _verifier.VerifyAsync(mandate, Profile, Hosts, CancellationToken.None)).Failure!.Code.Should().Be(Ap2ErrorCodes.MandateExpired);
    }

    [Fact]
    public async Task AnExpiryWithinTheClockSkew_StillVerifies()
    {
        var mandate = Mandates.Root(_platform, Mandates.Closed(CheckoutJwt, exp: Mandates.Issued + 10));
        _clock.Now = DateTimeOffset.FromUnixTimeSeconds(Mandates.Issued + 10).AddMinutes(4);

        (await _verifier.VerifyAsync(mandate, Profile, Hosts, CancellationToken.None)).Failure.Should().BeNull();
    }

    [Fact]
    public async Task ACheckoutHashThatIsNotTheJwtsHash_IsInvalid()
    {
        var mandate = Mandates.Root(_platform, Mandates.Closed(CheckoutJwt, checkoutHash: Mandates.Hash("other")));

        (await _verifier.VerifyAsync(mandate, Profile, Hosts, CancellationToken.None)).Failure!.Message.Should().Contain("checkout_hash");
    }

    [Fact]
    public async Task AnOpenMandateLeftUnclosed_IsAScopeMismatch()
    {
        var mandate = Mandates.Root(_platform, Mandates.Open(_agent.PublicJwk));

        (await _verifier.VerifyAsync(mandate, Profile, Hosts, CancellationToken.None)).Failure!.Code.Should().Be(Ap2ErrorCodes.MandateScopeMismatch);
    }

    [Fact]
    public async Task ATamperedDisclosure_DoesNotVerify()
    {
        var mandate = Mandates.Root(_platform, Mandates.Closed(CheckoutJwt));
        var forged = Mandates.Root(_platform, Mandates.Closed("eyJhbGciOiJFUzI1NiJ9.eyJpZCI6ImNoa18yIn0.c2ln"));
        var swapped = mandate[..mandate.IndexOf('~', StringComparison.Ordinal)] + forged[forged.IndexOf('~', StringComparison.Ordinal)..];

        (await _verifier.VerifyAsync(swapped, Profile, Hosts, CancellationToken.None)).Failure!.Code.Should().Be(Ap2ErrorCodes.MandateInvalidSignature);
    }

    [Fact]
    public async Task AChainLongerThanAp2Defines_IsRefused()
    {
        var open = Mandates.Root(_platform, Mandates.Open(_agent.PublicJwk));
        var middle = Mandates.Hop(_agent, open, Mandates.Open(_agent.PublicJwk), terminal: false);
        var mandate = Mandates.Chain(open, middle, Mandates.Hop(_agent, middle, Mandates.Closed(CheckoutJwt)));

        (await _verifier.VerifyAsync(mandate, Profile, Hosts, CancellationToken.None)).Failure!.Message.Should().Contain("at most");
    }

    [Fact]
    public async Task AKeyRotatedIntoTheProfile_IsFoundByRefreshing()
    {
        using var rotated = new MandateKey("platform_2027");
        _profiles.PublishLater(_platform.PublicJwk, rotated.PublicJwk);

        var (_, failure) = await _verifier.VerifyAsync(Mandates.Root(rotated, Mandates.Closed(CheckoutJwt)), Profile, Hosts, CancellationToken.None);

        failure.Should().BeNull();
        _profiles.Refreshes.Should().Be(1);
    }

    public void Dispose()
    {
        _platform.Dispose();
        _agent.Dispose();
    }
}
