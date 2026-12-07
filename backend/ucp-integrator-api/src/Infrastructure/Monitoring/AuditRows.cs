namespace UcpIntegrator.Infrastructure.Monitoring;

/// <summary>One row of <c>audit_entries</c> (ADR-0018). Written by <see cref="AuditLogWriter"/>; EF owns the schema, and writes the one entry saved with a session (<see cref="CompletionAudit"/>).</summary>
internal sealed class AuditEntryRow
{
    public Guid Id { get; init; }

    public DateTimeOffset OccurredAt { get; init; }

    public string RequestId { get; init; } = string.Empty;

    public string Transport { get; init; } = string.Empty;

    public string Operation { get; init; } = string.Empty;

    public string Capability { get; init; } = string.Empty;

    public string? AgentProfileUrl { get; init; }

    public bool BuyerLinked { get; init; }

    public int StatusCode { get; set; }

    public string Outcome { get; set; } = string.Empty;

    public string? ErrorCode { get; set; }

    public string? ResourceId { get; init; }

    public string? ResourceStatus { get; set; }

    public int DurationMs { get; init; }

    public string? RequestMasked { get; init; }

    public string? ResponseMasked { get; init; }

    /// <summary>Sealed by <c>PiiProtector</c> under <see cref="AuditLogWriter.RequestPurpose"/>; null when too large to keep.</summary>
    public string? RequestSealed { get; init; }

    public string? ResponseSealed { get; init; }

    /// <summary>A payload was over the size kept: its masked copy is cut short and it is not sealed.</summary>
    public bool Truncated { get; init; }
}

/// <summary>An Admin opened an entry's sealed payloads. Holds no personal data; outlives the entry (ADR-0018).</summary>
internal sealed class AuditRevealRow
{
    public Guid Id { get; init; }

    public Guid EntryId { get; init; }

    public Guid AdminId { get; init; }

    public DateTimeOffset RevealedAt { get; init; }
}

/// <summary>Live connector calls of one operation in one minute, added up across instances (ADR-0018).</summary>
internal sealed class UpstreamCallStatRow
{
    public DateTimeOffset BucketStart { get; init; }

    public string Operation { get; init; } = string.Empty;

    public int Calls { get; init; }

    public int PlatformErrors { get; init; }

    public int TransportErrors { get; init; }

    public int MappingErrors { get; init; }

    public long TotalMs { get; init; }

    public int MaxMs { get; init; }
}
