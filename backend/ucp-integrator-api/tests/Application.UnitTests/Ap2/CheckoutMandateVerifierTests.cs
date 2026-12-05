using System.Text.Json.Nodes;
using UcpIntegrator.Application.Ap2;
using UcpIntegrator.Application.UnitTests.Ucp.Signatures;

namespace UcpIntegrator.Application.UnitTests.Ap2;

public sealed class CheckoutMandateVerifierTests : IDisposable
{
    private const string CheckoutJwt = "eyJhbGciOiJFUzI1NiJ9.eyJpZCI6ImNoa18xIn0.c2ln";
    private static readonly Uri Profile = new("https://agent.test/profile.json");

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

        var (verified, failure) = await _verifier.VerifyAsync(mandate, Profile, CancellationToken.None);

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

        var (verified, failure) = await _verifier.VerifyAsync(mandate, Profile, CancellationToken.None);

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

        (await _verifier.VerifyAsync(Mandates.Root(other, Mandates.Closed(CheckoutJwt)), Profile, CancellationToken.None))
            .Failure!.Code.Should().Be(Ap2ErrorCodes.AgentMissingKey);
        (await _verifier.VerifyAsync(mandate, Profile, CancellationToken.None)).Failure!.Code.Should().Be(Ap2ErrorCodes.MandateInvalidSignature);
    }

    [Fact]
    public async Task AHopNotSignedByTheConfirmedKey_IsInvalid()
    {
        using var impostor = new MandateKey("agent_key");
        var open = Mandates.Root(_platform, Mandates.Open(_agent.PublicJwk));
        var mandate = Mandates.Chain(open, Mandates.Hop(impostor, open, Mandates.Closed(CheckoutJwt)));

        (await _verifier.VerifyAsync(mandate, Profile, CancellationToken.None)).Failure!.Code.Should().Be(Ap2ErrorCodes.MandateInvalidSignature);
    }

    [Fact]
    public async Task AHopBoundToAnotherMandate_IsInvalid()
    {
        var open = Mandates.Root(_platform, Mandates.Open(_agent.PublicJwk));
        var otherOpen = Mandates.Root(_platform, Mandates.Open(_agent.PublicJwk));
        var mandate = Mandates.Chain(open, Mandates.Hop(_agent, otherOpen, Mandates.Closed(CheckoutJwt)));

        var failure = (await _verifier.VerifyAsync(mandate, Profile, CancellationToken.None)).Failure!;

        failure.Code.Should().Be(Ap2ErrorCodes.MandateInvalidSignature);
        failure.Message.Should().Contain("not bound");
    }

    [Fact]
    public async Task AnIntermediateTypeAtTheEnd_IsInvalid()
    {
        var open = Mandates.Root(_platform, Mandates.Open(_agent.PublicJwk));
        var mandate = Mandates.Chain(open, Mandates.Hop(_agent, open, Mandates.Closed(CheckoutJwt), terminal: false));

        (await _verifier.VerifyAsync(mandate, Profile, CancellationToken.None)).Failure!.Code.Should().Be(Ap2ErrorCodes.MandateInvalidSignature);
    }

    [Fact]
    public async Task AnExpiredOpenMandate_IsExpired()
    {
        var open = Mandates.Root(_platform, Mandates.Open(_agent.PublicJwk, exp: Mandates.Issued + 10));
        var mandate = Mandates.Chain(open, Mandates.Hop(_agent, open, Mandates.Closed(CheckoutJwt)));
        _clock.Now = Mandates.Now.AddMinutes(10);

        (await _verifier.VerifyAsync(mandate, Profile, CancellationToken.None)).Failure!.Code.Should().Be(Ap2ErrorCodes.MandateExpired);
    }

    [Fact]
    public async Task AnExpiryWithinTheClockSkew_StillVerifies()
    {
        var mandate = Mandates.Root(_platform, Mandates.Closed(CheckoutJwt, exp: Mandates.Issued + 10));
        _clock.Now = DateTimeOffset.FromUnixTimeSeconds(Mandates.Issued + 10).AddMinutes(4);

        (await _verifier.VerifyAsync(mandate, Profile, CancellationToken.None)).Failure.Should().BeNull();
    }

    [Fact]
    public async Task ACheckoutHashThatIsNotTheJwtsHash_IsInvalid()
    {
        var mandate = Mandates.Root(_platform, Mandates.Closed(CheckoutJwt, checkoutHash: Mandates.Hash("other")));

        (await _verifier.VerifyAsync(mandate, Profile, CancellationToken.None)).Failure!.Message.Should().Contain("checkout_hash");
    }

    [Fact]
    public async Task AnOpenMandateLeftUnclosed_IsAScopeMismatch()
    {
        var mandate = Mandates.Root(_platform, Mandates.Open(_agent.PublicJwk));

        (await _verifier.VerifyAsync(mandate, Profile, CancellationToken.None)).Failure!.Code.Should().Be(Ap2ErrorCodes.MandateScopeMismatch);
    }

    [Fact]
    public async Task ATamperedDisclosure_DoesNotVerify()
    {
        var mandate = Mandates.Root(_platform, Mandates.Closed(CheckoutJwt));
        var forged = Mandates.Root(_platform, Mandates.Closed("eyJhbGciOiJFUzI1NiJ9.eyJpZCI6ImNoa18yIn0.c2ln"));
        var swapped = mandate[..mandate.IndexOf('~', StringComparison.Ordinal)] + forged[forged.IndexOf('~', StringComparison.Ordinal)..];

        (await _verifier.VerifyAsync(swapped, Profile, CancellationToken.None)).Failure!.Code.Should().Be(Ap2ErrorCodes.MandateInvalidSignature);
    }

    [Fact]
    public async Task AChainLongerThanAp2Defines_IsRefused()
    {
        var open = Mandates.Root(_platform, Mandates.Open(_agent.PublicJwk));
        var middle = Mandates.Hop(_agent, open, Mandates.Open(_agent.PublicJwk), terminal: false);
        var mandate = Mandates.Chain(open, middle, Mandates.Hop(_agent, middle, Mandates.Closed(CheckoutJwt)));

        (await _verifier.VerifyAsync(mandate, Profile, CancellationToken.None)).Failure!.Message.Should().Contain("at most");
    }

    [Fact]
    public async Task AKeyRotatedIntoTheProfile_IsFoundByRefreshing()
    {
        using var rotated = new MandateKey("platform_2027");
        _profiles.PublishLater(_platform.PublicJwk, rotated.PublicJwk);

        var (_, failure) = await _verifier.VerifyAsync(Mandates.Root(rotated, Mandates.Closed(CheckoutJwt)), Profile, CancellationToken.None);

        failure.Should().BeNull();
        _profiles.Refreshes.Should().Be(1);
    }

    public void Dispose()
    {
        _platform.Dispose();
        _agent.Dispose();
    }
}
