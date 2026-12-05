using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Domain.UnitTests.Agents;

public sealed class AgentTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Discover_TakesThePolicyStatusAndGoesByTheHost()
    {
        var agent = Agent.Discover("https://agent.example/.well-known/ucp", AgentStatus.PendingApproval, Now).Value;

        agent.Status.Should().Be(AgentStatus.PendingApproval);
        agent.Name.Should().Be("agent.example");
        agent.RegisteredByAdmin.Should().BeFalse();
    }

    [Fact]
    public void Register_StartsAllowed() =>
        Agent.Register("https://partner.example/ucp", "Partner", Now).Value.Status.Should().Be(AgentStatus.Allowed);

    [Theory]
    [InlineData("ftp://agent.example/ucp")]
    [InlineData("https://user:pw@agent.example/ucp")]
    [InlineData("https://agent.example/ucp#frag")]
    [InlineData("/relative")]
    public void ProfileUrl_MustBeAnAbsoluteWebUrl(string url) =>
        Agent.Discover(url, AgentStatus.Allowed, Now).Error.Should().Be(AgentErrors.ProfileUrlInvalid);

    [Fact]
    public void Approve_ThenDeny_ChangesStatusAndRevision()
    {
        var agent = Agent.Discover("https://agent.example/ucp", AgentStatus.PendingApproval, Now).Value;

        agent.Approve(Now.AddMinutes(1)).IsSuccess.Should().BeTrue();
        agent.Deny(Now.AddMinutes(2)).IsSuccess.Should().BeTrue();

        agent.Status.Should().Be(AgentStatus.Denied);
        agent.StatusChangedAt.Should().Be(Now.AddMinutes(2));
        agent.Revision.Should().Be(3);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(Agent.MaxRateLimitPerMinute + 1)]
    public void RateLimit_MustBeInRange(int limit) =>
        Agent.Register("https://p.example/ucp", null, Now).Value.SetRateLimit(limit, Now).Error.Should().Be(AgentErrors.RateLimitInvalid);

    [Fact]
    public void ApiKeys_AreCappedAndRevocable()
    {
        var agent = Agent.Register("https://p.example/ucp", null, Now).Value;
        var keys = Enumerable.Range(0, Agent.MaxActiveApiKeys).Select(i => agent.IssueApiKey($"p{i}", $"h{i}", "label", Now).Value).ToList();

        agent.IssueApiKey("px", "hx", null, Now).Error.Should().Be(AgentErrors.TooManyApiKeys);
        agent.RevokeApiKey(keys[0].Id, Now).IsSuccess.Should().BeTrue();
        agent.RevokeApiKey(keys[0].Id, Now).IsSuccess.Should().BeTrue();
        agent.IssueApiKey("px", "hx", null, Now).IsSuccess.Should().BeTrue();
        agent.RevokeApiKey(Guid.NewGuid(), Now).Error.Should().Be(AgentErrors.ApiKeyNotFound);
        keys[0].IsActive.Should().BeFalse();
    }
}
