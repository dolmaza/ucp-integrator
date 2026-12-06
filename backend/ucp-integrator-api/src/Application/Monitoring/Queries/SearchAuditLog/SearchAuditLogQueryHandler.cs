using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Monitoring.Dtos;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Monitoring.Queries.SearchAuditLog;

internal sealed class SearchAuditLogQueryHandler(IAuditReadService reads) : IQueryHandler<SearchAuditLogQuery, AuditPageDto>
{
    public const int MaxLimit = 200;
    private const int MaxTextLength = 255;

    public async Task<Result<AuditPageDto>> HandleAsync(SearchAuditLogQuery query, CancellationToken cancellationToken)
    {
        if ((query.Outcome is { Length: > 0 } outcome && !AuditOutcomes.All.Contains(outcome))
            || (query.Transport is { Length: > 0 } transport && transport is not ("rest" or "mcp"))
            || (query.From is { } from && query.To is { } to && from >= to))
        {
            return MonitoringErrors.InvalidFilter;
        }

        (DateTimeOffset, Guid)? before = null;
        if (!string.IsNullOrEmpty(query.Before))
        {
            if (AuditCursor.Decode(query.Before) is not { } cursor)
            {
                return MonitoringErrors.InvalidCursor;
            }

            before = cursor;
        }

        var text = query.Text?.Trim();
        var search = new AuditSearch(
            query.From, query.To, Blank(query.Operation), Blank(query.Outcome), Blank(query.Transport), Blank(query.Agent),
            string.IsNullOrEmpty(text) ? null : text[..Math.Min(text.Length, MaxTextLength)], before, Math.Clamp(query.Limit, 1, MaxLimit));
        return await reads.SearchAsync(search, cancellationToken);
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
