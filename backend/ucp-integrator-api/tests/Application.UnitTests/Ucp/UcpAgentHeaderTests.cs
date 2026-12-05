using UcpIntegrator.Application.Ucp.Negotiation;

namespace UcpIntegrator.Application.UnitTests.Ucp;

public sealed class UcpAgentHeaderTests
{
    [Theory]
    [InlineData("profile=\"https://agent.example/ucp\"", "https://agent.example/ucp", null)]
    [InlineData("profile=\"https://agent.example/ucp\";version=\"2026-08-25\"", "https://agent.example/ucp", "2026-08-25")]
    [InlineData("profile=\"https://agent.example/ucp\", version=\"2026-08-25\"", "https://agent.example/ucp", "2026-08-25")]
    [InlineData("other=1, profile=\"https://a.example/p\"", "https://a.example/p", null)]
    public void TryParse_ReadsTheProfileAndVersion(string header, string profile, string? version)
    {
        UcpAgentHeader.TryParse(header, out var parsed).Should().BeTrue();

        parsed!.Profile.Should().Be(profile);
        parsed.Version.Should().Be(version);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://agent.example/ucp")]
    [InlineData("profile=https")]
    [InlineData("profile=\"unterminated")]
    [InlineData("version=\"2026-08-25\"")]
    public void TryParse_RejectsHeadersWithoutAProfileString(string? header) =>
        UcpAgentHeader.TryParse(header, out _).Should().BeFalse();
}
