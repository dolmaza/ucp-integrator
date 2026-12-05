using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Monitoring.Dtos;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Monitoring.Queries.GetMonitoringSummary;

internal sealed class GetMonitoringSummaryQueryHandler(IMonitoringReadService reads, TimeProvider clock)
    : IQueryHandler<GetMonitoringSummaryQuery, MonitoringSummaryDto>
{
    public async Task<Result<MonitoringSummaryDto>> HandleAsync(GetMonitoringSummaryQuery query, CancellationToken cancellationToken) =>
        MonitoringWindow.Find(query.Window) is { } window
            ? await reads.GetSummaryAsync(window, clock.GetUtcNow(), cancellationToken)
            : MonitoringErrors.InvalidWindow;
}
