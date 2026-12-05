using UcpIntegrator.Api.Authorization;
using UcpIntegrator.Api.Extensions;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Webhooks.Commands.ReplayWebhook;
using UcpIntegrator.Application.Webhooks.Dtos;
using UcpIntegrator.Application.Webhooks.Queries.GetWebhookDelivery;
using UcpIntegrator.Application.Webhooks.Queries.ListWebhookDeliveries;

namespace UcpIntegrator.Api.Endpoints.Webhooks;

/// <summary>The order events sent to agent platforms: the queue, what was delivered, the dead letters, and replay.</summary>
internal sealed class WebhookDeliveryEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var deliveries = app.MapGroup("/admin/webhooks/deliveries").WithTags("Webhooks");
        deliveries.MapGet("/", async (string? status, int? page, int? pageSize,
                    IQueryHandler<ListWebhookDeliveriesQuery, WebhookDeliveryPageDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ListWebhookDeliveriesQuery(status, page ?? 1, pageSize ?? 25), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("ListWebhookDeliveries")
            .WithSummary("Order events sent to agents, newest first; filter by status pending, delivered or dead_lettered.")
            .Produces<WebhookDeliveryPageDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest);
        deliveries.MapGet("/{id:guid}", async (Guid id, IQueryHandler<GetWebhookDeliveryQuery, WebhookDeliveryDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new GetWebhookDeliveryQuery(id), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("GetWebhookDelivery")
            .WithSummary("One order event and its last attempt.")
            .Produces<WebhookDeliveryDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        deliveries.MapPost("/{id:guid}/replay", async (Guid id, ICommandHandler<ReplayWebhookCommand, WebhookDeliveryDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ReplayWebhookCommand(id), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.ManageIntegration)
            .WithName("ReplayWebhookDelivery")
            .WithSummary("Send a dead-lettered event again, as the same event, with a fresh round of retries.")
            .Produces<WebhookDeliveryDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
