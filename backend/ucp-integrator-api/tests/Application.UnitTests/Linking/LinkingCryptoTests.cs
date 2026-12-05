using UcpIntegrator.Application.Linking;

namespace UcpIntegrator.Application.UnitTests.Linking;

public sealed class LinkingCryptoTests
{
    // RFC 7636 Appendix B.
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private const string Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

    [Fact]
    public void Pkce_MatchesTheRfcExample() => LinkingCrypto.VerifyPkce(Verifier, Challenge).Should().BeTrue();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXK")]
    [InlineData("too-short")]
    public void Pkce_RefusesAnyOtherVerifier(string? verifier) => LinkingCrypto.VerifyPkce(verifier, Challenge).Should().BeFalse();

    [Theory]
    [InlineData(Challenge, true)]
    [InlineData("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-c", false)]
    [InlineData("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw+cM", false)]
    [InlineData(null, false)]
    public void AChallenge_IsAnS256Digest(string? challenge, bool valid) => LinkingCrypto.IsValidChallenge(challenge).Should().Be(valid);

    [Fact]
    public void AnOtp_HasTheConfiguredDigits()
    {
        var otp = LinkingCrypto.NewOtp(6);

        otp.Should().HaveLength(6).And.MatchRegex("^[0-9]{6}$");
    }

    [Fact]
    public void Secrets_AreUnguessable() =>
        LinkingCrypto.NewSecret("ucpat_").Should().StartWith("ucpat_").And.NotBe(LinkingCrypto.NewSecret("ucpat_"));
}
