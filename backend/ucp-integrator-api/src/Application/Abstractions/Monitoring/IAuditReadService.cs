using UcpIntegrator.Application.Monitoring.Dtos;

namespace UcpIntegrator.Application.Abstractions.Monitoring;

public interface IAuditReadService
{
    Task<AuditPageDto> SearchAsync(AuditSearch search, CancellationToken cancellationToken);

    Task<AuditEntryDto?> GetAsync(Guid id, CancellationToken cancellationToken);
}

/// <param name="Text">Matches a Request-Id, a resource id or an error code exactly.</param>
/// <param name="Before">Keyset cursor: entries strictly older than this (time, id) pair.</param>
public sealed record AuditSearch(
    DateTimeOffset? From,
    DateTimeOffset? To,
    string? Operation,
    string? Outcome,
    string? Transport,
    string? Agent,
    string? Text,
    (DateTimeOffset At, Guid Id)? Before,
    int Limit);
