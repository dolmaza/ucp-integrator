namespace UcpIntegrator.Application.Abstractions.Monitoring;

/// <summary>One UCP operation as the audit log keeps it (ADR-0018). Payloads are raw here; the log masks and seals them.</summary>
public sealed record AuditRecord(
    DateTimeOffset OccurredAt,
    string RequestId,
    string Transport,
    string Operation,
    string Capability,
    string? AgentProfileUrl,
    bool BuyerLinked,
    int StatusCode,
    string Outcome,
    string? ErrorCode,
    string? ResourceId,
    string? ResourceStatus,
    int DurationMs,
    ReadOnlyMemory<byte> Request,
    ReadOnlyMemory<byte> Response);

/// <summary>How a UCP operation ended, as the audit log and metrics name it.</summary>
public static class AuditOutcomes
{
    /// <summary>The operation did what was asked.</summary>
    public const string Success = "success";

    /// <summary>A business answer whose messages carry an error (out of stock, a mandate that does not match).</summary>
    public const string Refused = "refused";

    /// <summary>A protocol error: the call was not accepted (signature, rate limit, malformed request, not found).</summary>
    public const string Rejected = "rejected";

    /// <summary>The gateway or the platform failed (a 5xx).</summary>
    public const string Failed = "failed";

    public static readonly IReadOnlyList<string> All = [Success, Refused, Rejected, Failed];
}
