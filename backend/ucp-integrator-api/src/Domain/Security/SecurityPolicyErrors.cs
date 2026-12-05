using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Domain.Security;

public static class SecurityPolicyErrors
{
    public static readonly Error RateLimitInvalid = Error.Validation(
        "SecurityPolicy.RateLimitInvalid", $"The default rate limit is between 1 and {SecurityPolicy.MaxRateLimitPerMinute} requests a minute.");

    public static readonly Error RetentionInvalid = Error.Validation(
        "SecurityPolicy.RetentionInvalid",
        $"Keep data between {SecurityPolicy.MinRetentionDays} and {SecurityPolicy.MaxRetentionDays} days.");

    public static readonly Error NewAgentStatusInvalid = Error.Validation(
        "SecurityPolicy.NewAgentStatusInvalid", "New agents are either allowed, denied, or held for approval.");

    public static readonly Error StaleRevision = Error.Conflict(
        "SecurityPolicy.StaleRevision", "Someone else changed the security policy. Reload and apply your edits again.");
}
