using System.Net;
using UcpIntegrator.Api.Authorization;

namespace UcpIntegrator.Api.EndToEndTests;

/// <summary>What a per-IP rate limit counts as one client.</summary>
public sealed class ClientNetworkTests
{
    [Theory]
    [InlineData("203.0.113.7", "203.0.113.7")]
    [InlineData("::ffff:203.0.113.7", "203.0.113.7")]
    [InlineData("2001:db8:1:2:3:4:5:6", "2001:db8:1:2::/64")]
    [InlineData("2001:db8:1:2:ffff:ffff:ffff:ffff", "2001:db8:1:2::/64")]
    [InlineData("2001:db8:1:3::1", "2001:db8:1:3::/64")]
    public void Of_CountsAnIpv4AddressOrAnIpv6Slash64(string address, string expected) =>
        ClientNetwork.Of(IPAddress.Parse(address)).Should().Be(expected);

    [Fact]
    public void Of_WithoutAnAddress_IsOneSharedClient() => ClientNetwork.Of(null).Should().Be("unknown");
}
