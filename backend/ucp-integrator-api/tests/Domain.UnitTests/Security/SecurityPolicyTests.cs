using UcpIntegrator.Domain.Agents;
using UcpIntegrator.Domain.Security;

namespace UcpIntegrator.Domain.UnitTests.Security;

public sealed class SecurityPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Defaults_AreSecure()
    {
        var policy = SecurityPolicy.Defaults();

        policy.RequireSignedRequests.Should().BeTrue();
        policy.NewAgentStatus.Should().Be(AgentStatus.PendingApproval);
        policy.DataRetentionDays.Should().Be(90);
    }

    [Theory]
    [InlineData(0, 90)]
    [InlineData(120, 0)]
    [InlineData(120, SecurityPolicy.MaxRetentionDays + 1)]
    public void Create_RejectsOutOfRangeValues(int rateLimit, int retentionDays) =>
        SecurityPolicy.Create(true, AgentStatus.Allowed, rateLimit, retentionDays, Now).IsFailure.Should().BeTrue();

    [Fact]
    public void Update_ChecksTheRevision()
    {
        var policy = SecurityPolicy.Create(true, AgentStatus.PendingApproval, 120, 90, Now).Value;

        policy.EnsureRevision(2).Error.Should().Be(SecurityPolicyErrors.StaleRevision);
        policy.Update(false, AgentStatus.Allowed, 60, 30, Now).IsSuccess.Should().BeTrue();

        policy.Revision.Should().Be(2);
        policy.DataRetention.Should().Be(TimeSpan.FromDays(30));
    }
}
