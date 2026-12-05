namespace UcpIntegrator.Infrastructure.IntegrationTests.Security;

public sealed class PiiProtectorTests
{
    [Fact]
    public void Seal_ThenOpen_RoundTrips_WithoutLeakingThePlaintext()
    {
        var pii = TestPii.Create();

        var sealedText = pii.Seal("+995 555 12 34 56", "customers.phone");

        sealedText.Should().StartWith("pii1:").And.NotContain("555");
        pii.Open(sealedText, "customers.phone").Should().Be("+995 555 12 34 56");
    }

    [Fact]
    public void Open_RefusesAnotherPurposeOrKey()
    {
        var pii = TestPii.Create();
        var sealedText = pii.Seal("secret", "a");

        pii.Open(sealedText, "b").Should().BeNull();
        TestPii.Create().Open(sealedText, "a").Should().BeNull();
        pii.Open("plain text", "a").Should().BeNull();
    }
}
