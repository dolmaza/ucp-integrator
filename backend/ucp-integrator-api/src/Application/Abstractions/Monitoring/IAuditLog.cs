namespace UcpIntegrator.Application.Abstractions.Monitoring;

/// <summary>
/// Where UCP operations are written down (ADR-0018). <see cref="Record"/> never waits on storage: the entry is queued and
/// written in the background, so the audit trail cannot slow or fail an agent's call.
/// </summary>
public interface IAuditLog
{
    void Record(AuditRecord record);
}
