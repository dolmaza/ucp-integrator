using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Monitoring.Dtos;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Monitoring.Queries.GetAuditEntry;

internal sealed class GetAuditEntryQueryHandler(IAuditReadService reads) : IQueryHandler<GetAuditEntryQuery, AuditEntryDto>
{
    public async Task<Result<AuditEntryDto>> HandleAsync(GetAuditEntryQuery query, CancellationToken cancellationToken) =>
        await reads.GetAsync(query.Id, cancellationToken) is { } entry ? entry : MonitoringErrors.EntryNotFound;
}
