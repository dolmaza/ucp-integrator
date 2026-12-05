using UcpIntegrator.Application.Monitoring.Dtos;

namespace UcpIntegrator.Application.Abstractions.Monitoring;

/// <summary>Opens an audit entry's sealed payloads, writing down who looked first (ADR-0018).</summary>
public interface IAuditRevealer
{
    /// <returns>Null when there is no such entry. Throws when the reveal cannot be recorded: then nothing is revealed.</returns>
    Task<RevealedAuditPayloadDto?> RevealAsync(Guid entryId, Guid adminId, DateTimeOffset at, CancellationToken cancellationToken);
}
