namespace UcpIntegrator.Application.Abstractions.Monitoring;

/// <summary>
/// Where UCP operations are written down (ADR-0018). <see cref="Record"/> never waits on storage: the entry is queued and
/// written in the background, so the audit trail cannot slow or fail an agent's call. A full queue drops the entry.
/// <see cref="RecordNowAsync"/> is for the entries that must not be dropped (Complete Checkout, security review M10).
/// </summary>
public interface IAuditLog
{
    void Record(AuditRecord record);

    /// <summary>
    /// Writes the entry before returning; over the entry <paramref name="entryId"/> names, when the session's own
    /// transaction already saved one (<see cref="ICompletionAudit"/>). A failure is logged and counted, never thrown.
    /// </summary>
    Task RecordNowAsync(AuditRecord record, Guid? entryId, CancellationToken cancellationToken);
}
