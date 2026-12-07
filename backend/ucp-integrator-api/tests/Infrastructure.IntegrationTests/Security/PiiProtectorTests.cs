using UcpIntegrator.Infrastructure.Security.Pii;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Security;

public sealed class PiiProtectorTests
{
    [Fact]
    public void Seal_ThenOpen_RoundTrips_WithoutLeakingThePlaintext()
    {
        var pii = TestPii.Create();

        var sealedText = pii.Seal("+995 555 12 34 56", "customers.phone");

        sealedText.Should().StartWith(pii.CurrentPrefix).And.StartWith("pii2:").And.NotContain("555");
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

    [Fact]
    public void APreviousKey_StillOpensWhatItSealed_AndTheCurrentKeySealsNewValues()
    {
        var oldKey = TestPii.NewKey();
        var newKey = TestPii.NewKey();
        var before = TestPii.Create(oldKey);
        var sealedBefore = before.Seal("secret", "a");

        var rotating = TestPii.Create(newKey, oldKey);

        rotating.Open(sealedBefore, "a").Should().Be("secret");
        var sealedAfter = rotating.Seal("secret", "a");
        PiiProtector.KeyIdOf(sealedAfter).Should().NotBe(PiiProtector.KeyIdOf(sealedBefore));
        TestPii.Create(newKey).Open(sealedAfter, "a").Should().Be("secret");
        TestPii.Create(newKey).Open(sealedBefore, "a").Should().BeNull("the previous key is gone");
    }

    [Fact]
    public void AValueFromBeforeKeyIds_OpensUnderWhicheverHeldKeySealedIt()
    {
        var oldKey = TestPii.NewKey();
        var legacy = "pii1:" + TestPii.Create(oldKey).Seal("secret", "a").Split(':', 3)[2];

        PiiProtector.KeyIdOf(legacy).Should().BeNull();
        TestPii.Create(oldKey).Open(legacy, "a").Should().Be("secret");
        TestPii.Create(TestPii.NewKey(), oldKey).Open(legacy, "a").Should().Be("secret");
        TestPii.Create().Open(legacy, "a").Should().BeNull();
    }

    [Fact]
    public void AKeyId_IsStableForAKey_AndSaysNothingOfIt()
    {
        var key = TestPii.NewKey();

        TestPii.Ring(key).Current.Id.Should().Be(TestPii.Ring(key).Current.Id).And.MatchRegex("^[0-9a-f]{8}$");
        TestPii.Ring(key).Current.Id.Should().NotBe(TestPii.Ring().Current.Id);
        TestPii.Ring(key, key, " ").Previous.Should().BeEmpty("the current key and blanks are not previous keys");
    }
}
