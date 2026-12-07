using UcpIntegrator.Api.Authorization;
using UcpIntegrator.Api.Extensions;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.AdminActions.Queries.ListAdminActions;
using UcpIntegrator.Application.Monitoring.Commands.RevealAuditEntry;
using UcpIntegrator.Application.Monitoring.Dtos;
using UcpIntegrator.Application.Monitoring.Queries.GetAuditEntry;
using UcpIntegrator.Application.Monitoring.Queries.GetMonitoringAlerts;
using UcpIntegrator.Application.Monitoring.Queries.GetMonitoringSummary;
using UcpIntegrator.Application.Monitoring.Queries.SearchAuditLog;

namespace UcpIntegrator.Api.Endpoints.Monitoring;

/// <summary>The monitoring dashboard, the overview's alerts and the audit log of agent calls (ADR-0018).</summary>
internal sealed class MonitoringEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var monitoring = app.MapGroup("/admin/monitoring").WithTags("Monitoring");
        monitoring.MapGet("/summary", async (string? window, IQueryHandler<GetMonitoringSummaryQuery, MonitoringSummaryDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new GetMonitoringSummaryQuery(window), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("GetMonitoringSummary")
            .WithSummary("Traffic, latency and errors by operation, transport and agent, the checkout funnel and upstream health over 1h, 24h or 7d.")
            .Produces<MonitoringSummaryDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest);
        monitoring.MapGet("/alerts", async (IQueryHandler<GetMonitoringAlertsQuery, MonitoringAlertsDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new GetMonitoringAlertsQuery(), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("GetMonitoringAlerts")
            .WithSummary("What needs attention now: gateway errors, upstream failures, dead-lettered webhooks and slow responses over the last 15 minutes.")
            .Produces<MonitoringAlertsDto>();

        var audit = app.MapGroup("/admin/audit").WithTags("Audit");
        audit.MapGet("/", async (
                    DateTimeOffset? from, DateTimeOffset? to, string? operation, string? outcome, string? transport, string? agent, string? q,
                    string? before, int? limit, IQueryHandler<SearchAuditLogQuery, AuditPageDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new SearchAuditLogQuery(from, to, operation, outcome, transport, agent, q, before, limit ?? 50), ct))
                .ToHttpResult(TypedResults.Ok))
            .WithName("SearchAuditLog")
            .WithSummary("Agent calls, newest first, with personal data masked. q matches a Request-Id, resource id or error code; before is the previous page's nextCursor.")
            .Produces<AuditPageDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest);
        audit.MapGet("/{id:guid}", async (Guid id, IQueryHandler<GetAuditEntryQuery, AuditEntryDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new GetAuditEntryQuery(id), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("GetAuditEntry")
            .WithSummary("One agent call with its masked request and response, and who has revealed it.")
            .Produces<AuditEntryDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        audit.MapPost("/{id:guid}/reveal", async (Guid id, ICommandHandler<RevealAuditEntryCommand, RevealedAuditPayloadDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new RevealAuditEntryCommand(id), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.RevealPersonalData)
            .WithName("RevealAuditEntry")
            .WithSummary("The call's request and response unmasked. Admins only; the reveal is recorded before anything is shown.")
            .Produces<RevealedAuditPayloadDto>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        app.MapGet("/admin/admin-actions", async (
                    Guid? before, string? action, int? limit, IQueryHandler<ListAdminActionsQuery, IReadOnlyList<AdminActionDto>> handler,
                    CancellationToken ct) =>
                (await handler.HandleAsync(new ListAdminActionsQuery(before, action, limit ?? 50), ct)).ToHttpResult(TypedResults.Ok))
            .WithTags("Audit")
            .RequireAuthorization(AuthorizationPolicies.ManageSecurity)
            .WithName("ListAdminActions")
            .WithSummary("What admins did, newest first: who, from which address, what, and whether it worked. Admins only. before is the last id of the previous page.")
            .Produces<IReadOnlyList<AdminActionDto>>();
    }
}
