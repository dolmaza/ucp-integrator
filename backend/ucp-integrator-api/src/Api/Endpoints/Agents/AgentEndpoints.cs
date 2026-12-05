using UcpIntegrator.Api.Authorization;
using UcpIntegrator.Api.Endpoints.Agents.Contracts;
using UcpIntegrator.Api.Extensions;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Agents.Commands.ChangeAgentStatus;
using UcpIntegrator.Application.Agents.Commands.IssueApiKey;
using UcpIntegrator.Application.Agents.Commands.RegisterAgent;
using UcpIntegrator.Application.Agents.Commands.RevokeApiKey;
using UcpIntegrator.Application.Agents.Commands.UpdateAgent;
using UcpIntegrator.Application.Agents.Dtos;
using UcpIntegrator.Application.Agents.Queries.GetAgent;
using UcpIntegrator.Application.Agents.Queries.ListAgents;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Api.Endpoints.Agents;

/// <summary>The agent registry: who may shop here, how fast, and with which API keys (ADR-0007, ADR-0012).</summary>
internal sealed class AgentEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/admin/agents").WithTags("Agents");

        group.MapGet("/", async (IQueryHandler<ListAgentsQuery, IReadOnlyList<AgentSummaryDto>> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ListAgentsQuery(), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("ListAgents")
            .WithSummary("Every agent in the registry, those awaiting approval first.")
            .Produces<IReadOnlyList<AgentSummaryDto>>();

        group.MapGet("/{id:guid}", async (Guid id, IQueryHandler<GetAgentQuery, AgentDetailsDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new GetAgentQuery(id), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("GetAgent")
            .WithSummary("One agent with its API keys (prefixes only).")
            .Produces<AgentDetailsDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/", async (RegisterAgentRequest request, ICommandHandler<RegisterAgentCommand, AgentDetailsDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new RegisterAgentCommand(request.ProfileUrl, request.Name), ct))
                .ToHttpResult(agent => TypedResults.Created($"/admin/agents/{agent.Agent.Id}", agent)))
            .RequireAuthorization(AuthorizationPolicies.ManageIntegration)
            .WithName("RegisterAgent")
            .WithSummary("Add a partner platform by its profile URL, allowed from the start.")
            .Produces<AgentDetailsDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPut("/{id:guid}", async (Guid id, UpdateAgentRequest request, ICommandHandler<UpdateAgentCommand, AgentDetailsDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new UpdateAgentCommand(id, request.Revision, request.Name, request.RateLimitPerMinute), ct))
                .ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.ManageIntegration)
            .WithName("UpdateAgent")
            .WithSummary("Rename an agent or set its own rate limit.")
            .Produces<AgentDetailsDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/{id:guid}/approve", (Guid id, ICommandHandler<ChangeAgentStatusCommand, AgentDetailsDto> handler, CancellationToken ct) =>
                ChangeStatusAsync(id, AgentStatus.Allowed, handler, ct))
            .RequireAuthorization(AuthorizationPolicies.ManageIntegration)
            .WithName("ApproveAgent")
            .WithSummary("Let the agent shop here.")
            .Produces<AgentDetailsDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{id:guid}/deny", (Guid id, ICommandHandler<ChangeAgentStatusCommand, AgentDetailsDto> handler, CancellationToken ct) =>
                ChangeStatusAsync(id, AgentStatus.Denied, handler, ct))
            .RequireAuthorization(AuthorizationPolicies.ManageIntegration)
            .WithName("DenyAgent")
            .WithSummary("Refuse the agent's requests from now on.")
            .Produces<AgentDetailsDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{id:guid}/api-keys", async (
                    Guid id, IssueApiKeyRequest request, HttpContext http, ICommandHandler<IssueApiKeyCommand, IssuedApiKeyDto> handler, CancellationToken ct) =>
                {
                    var issued = await handler.HandleAsync(new IssueApiKeyCommand(id, request.Label), ct);
                    http.Response.Headers.CacheControl = "no-store";
                    return issued.ToHttpResult(key => TypedResults.Created($"/admin/agents/{id}", key));
                })
            .RequireAuthorization(AuthorizationPolicies.ManageIntegration)
            .WithName("IssueAgentApiKey")
            .WithSummary("Issue an API key. The secret is in this response only; it cannot be shown again.")
            .Produces<IssuedApiKeyDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapDelete("/{id:guid}/api-keys/{keyId:guid}", async (
                    Guid id, Guid keyId, ICommandHandler<RevokeApiKeyCommand, AgentDetailsDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new RevokeApiKeyCommand(id, keyId), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.ManageIntegration)
            .WithName("RevokeAgentApiKey")
            .WithSummary("Revoke an API key at once.")
            .Produces<AgentDetailsDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> ChangeStatusAsync(
        Guid id, AgentStatus status, ICommandHandler<ChangeAgentStatusCommand, AgentDetailsDto> handler, CancellationToken ct) =>
        (await handler.HandleAsync(new ChangeAgentStatusCommand(id, status), ct)).ToHttpResult(TypedResults.Ok);
}
