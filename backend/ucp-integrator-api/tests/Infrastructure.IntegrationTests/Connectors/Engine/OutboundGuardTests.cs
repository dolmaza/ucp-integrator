using System.Net;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Outbound;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Connectors.Engine;

public sealed class OutboundGuardTests
{
    private static readonly ConnectorDefinition Definition = new()
    {
        BaseUrl = "https://shop.example/api/v1",
        AllowedUrls = ["https://auth.example/oauth/"],
    };

    [Theory]
    [InlineData("https://shop.example/api/v1/products", true)]
    [InlineData("https://shop.example/api/v1", true)]
    [InlineData("https://auth.example/oauth/token", true)]
    [InlineData("https://shop.example/admin", false)]
    [InlineData("https://shop.example/api/v10/products", false)]
    [InlineData("https://shop.example.evil.com/api/v1/products", false)]
    [InlineData("http://shop.example/api/v1/products", false)]
    [InlineData("https://shop.example:8443/api/v1/products", false)]
    [InlineData("https://shop.example/api/v1/../../admin", false)]
    public void IsAllowed_OnlyUnderTheBaseOrAnAllowedUrl(string url, bool allowed) =>
        OutboundUrlPolicy.IsAllowed(new Uri(url), Definition).Should().Be(allowed);

    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("2a00:1450:4001::200e", true)]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("172.16.0.1", false)]
    [InlineData("192.168.1.1", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("::1", false)]
    [InlineData("fc00::1", false)]
    [InlineData("fe80::1", false)]
    [InlineData("::ffff:127.0.0.1", false)]
    [InlineData("::ffff:10.0.0.1", false)]
    // Security review L4: prefixes that a translator or tunnel turns into an IPv4 address.
    [InlineData("64:ff9b::a00:1", false)]
    [InlineData("64:ff9b::808:808", false)]
    [InlineData("64:ff9b:1::a00:1", false)]
    [InlineData("2002:a00:1::1", false)]
    [InlineData("2002:c0a8:101::", false)]
    [InlineData("2001:0:4136:e378:8000:63bf:3fff:fdd2", false)]
    [InlineData("::10.0.0.1", false)]
    [InlineData("2001:4860:4860::8888", true)]
    [InlineData("64:ff9c::1", true)]
    public void IsPublic_RejectsLoopbackPrivateAndLinkLocalAddresses(string address, bool isPublic) =>
        NetworkGuard.IsPublic(IPAddress.Parse(address)).Should().Be(isPublic);
}
