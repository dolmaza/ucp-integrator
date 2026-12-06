using UcpIntegrator.Application.Abstractions.Security;

namespace UcpIntegrator.Application.UnitTests.Secrets;

/// <summary>The hosts a secret may be sent to: how entries are written and what they match.</summary>
public sealed class SecretHostsTests
{
    [Theory]
    [InlineData("shop.example", "shop.example")]
    [InlineData(" Shop.Example ", "shop.example")]
    [InlineData("shop.example:8443", "shop.example:8443")]
    [InlineData("shop.example:443", "shop.example:443")]
    [InlineData("mock-shop", "mock-shop")]
    [InlineData("203.0.113.7", "203.0.113.7")]
    public void Normalize_AcceptsAHostWithAnOptionalPort(string entry, string expected) =>
        SecretHosts.Normalize(entry).Should().Be(expected);

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("https://shop.example")]
    [InlineData("shop.example/api")]
    [InlineData("*.shop.example")]
    [InlineData("user@shop.example")]
    [InlineData("shop.example:99999")]
    [InlineData("shop example")]
    public void Normalize_RefusesAnythingThatIsNotAHost(string? entry) =>
        SecretHosts.Normalize(entry).Should().BeNull();

    [Theory]
    [InlineData("https://shop.example/wp-json/x", true)]
    [InlineData("https://SHOP.example:8443/x", true)]
    [InlineData("http://shop.example/x", true)]
    [InlineData("https://evil.example/x", false)]
    [InlineData("https://shop.example.evil.example/x", false)]
    [InlineData("https://sub.shop.example/x", false)]
    [InlineData("ftp://shop.example/x", false)]
    public void Allow_AHostEntry_MatchesThatHostOnAnyPort(string destination, bool expected) =>
        SecretHosts.Allow(["shop.example"], new Uri(destination)).Should().Be(expected);

    [Theory]
    [InlineData("https://shop.example:8443/x", true)]
    [InlineData("https://shop.example/x", false)]
    [InlineData("https://shop.example:9000/x", false)]
    public void Allow_AHostAndPortEntry_MatchesThatPortOnly(string destination, bool expected) =>
        SecretHosts.Allow(["shop.example:8443"], new Uri(destination)).Should().Be(expected);

    [Fact]
    public void Allow_ASecretBoundToNoHost_GoesNowhere() =>
        SecretHosts.Allow([], new Uri("https://shop.example/x")).Should().BeFalse();
}
