using UcpIntegrator.BuildingBlocks.Domain;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Domain.Security;

/// <summary>
/// How the gateway treats agents and the data it keeps (ADR-0007, ADR-0012): whether requests must be signed, what
/// status a newly seen agent gets, the default per-agent rate limit, and how long personal data is retained.
/// </summary>
public sealed class SecurityPolicy : AggregateRoot<Guid>
{
    public const int MaxRateLimitPerMinute = Agent.MaxRateLimitPerMinute;
    public const int MinRetentionDays = 1;
    public const int MaxRetentionDays = 3650;

    private SecurityPolicy(Guid id, bool requireSignedRequests, AgentStatus newAgentStatus, int rateLimit, int retentionDays, DateTimeOffset now)
        : base(id)
    {
        RequireSignedRequests = requireSignedRequests;
        NewAgentStatus = newAgentStatus;
        DefaultRateLimitPerMinute = rateLimit;
        DataRetentionDays = retentionDays;
        UpdatedAt = now;
    }

    /// <summary>For EF Core materialization.</summary>
    private SecurityPolicy()
        : base(Guid.Empty)
    {
    }

    /// <summary>Refuse requests that carry neither a valid signature nor an API key. On by default.</summary>
    public bool RequireSignedRequests { get; private set; } = true;

    /// <summary>What a platform gets the first time it authenticates. Held for approval by default.</summary>
    public AgentStatus NewAgentStatus { get; private set; } = AgentStatus.PendingApproval;

    public int DefaultRateLimitPerMinute { get; private set; } = 120;

    /// <summary>How long personal data and the records carrying it are kept (default 90 days).</summary>
    public int DataRetentionDays { get; private set; } = 90;

    public int Revision { get; private set; } = 1;

    public DateTimeOffset UpdatedAt { get; private set; }

    public TimeSpan DataRetention => TimeSpan.FromDays(DataRetentionDays);

    /// <summary>What applies before an admin has saved anything; never persisted as such.</summary>
    public static SecurityPolicy Defaults() => new();

    public static Result<SecurityPolicy> Create(
        bool requireSignedRequests, AgentStatus newAgentStatus, int rateLimit, int retentionDays, DateTimeOffset now)
    {
        var valid = Validate(newAgentStatus, rateLimit, retentionDays);
        return valid.IsFailure
            ? Result.Failure<SecurityPolicy>(valid.Error)
            : new SecurityPolicy(Guid.CreateVersion7(), requireSignedRequests, newAgentStatus, rateLimit, retentionDays, now);
    }

    public Result EnsureRevision(int expectedRevision) =>
        expectedRevision == Revision ? Result.Success() : Result.Failure(SecurityPolicyErrors.StaleRevision);

    public Result Update(bool requireSignedRequests, AgentStatus newAgentStatus, int rateLimit, int retentionDays, DateTimeOffset now)
    {
        var valid = Validate(newAgentStatus, rateLimit, retentionDays);
        if (valid.IsFailure)
        {
            return valid;
        }

        RequireSignedRequests = requireSignedRequests;
        NewAgentStatus = newAgentStatus;
        DefaultRateLimitPerMinute = rateLimit;
        DataRetentionDays = retentionDays;
        UpdatedAt = now;
        Revision++;
        return Result.Success();
    }

    private static Result Validate(AgentStatus newAgentStatus, int rateLimit, int retentionDays)
    {
        if (!Enum.IsDefined(newAgentStatus))
        {
            return Result.Failure(SecurityPolicyErrors.NewAgentStatusInvalid);
        }

        if (rateLimit is < 1 or > MaxRateLimitPerMinute)
        {
            return Result.Failure(SecurityPolicyErrors.RateLimitInvalid);
        }

        return retentionDays is < MinRetentionDays or > MaxRetentionDays ? Result.Failure(SecurityPolicyErrors.RetentionInvalid) : Result.Success();
    }
}
