using UcpIntegrator.Api.Authorization;
using UcpIntegrator.Api.Endpoints.Connector.Contracts;
using UcpIntegrator.Api.Extensions;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Connectors.Commands.CreateConnector;
using UcpIntegrator.Application.Connectors.Commands.DiscardDraft;
using UcpIntegrator.Application.Connectors.Commands.PublishVersion;
using UcpIntegrator.Application.Connectors.Commands.RollBack;
using UcpIntegrator.Application.Connectors.Commands.RunTest;
using UcpIntegrator.Application.Connectors.Commands.SaveDraft;
using UcpIntegrator.Application.Connectors.Commands.StartDraft;
using UcpIntegrator.Application.Connectors.Dtos;
using UcpIntegrator.Application.Connectors.Queries.GetConnector;
using UcpIntegrator.Application.Connectors.Queries.GetConnectorVersion;
using UcpIntegrator.Application.Connectors.Queries.GetOperationContracts;
using UcpIntegrator.Application.Connectors.Queries.ListConnectorTemplates;
using UcpIntegrator.Application.Connectors.Queries.ListTestRuns;
using UcpIntegrator.Application.Connectors.Testing;

namespace UcpIntegrator.Api.Endpoints.Connector;

/// <summary>The store connector: its versions, their definitions, test runs, publishing and rollback.</summary>
internal sealed class ConnectorEndpoints : IEndpointGroup
{
    public const string RoutePrefix = "/admin/connector";

    public void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(RoutePrefix).WithTags("Connector");

        group.MapGet("/", async (IQueryHandler<GetConnectorQuery, ConnectorDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new GetConnectorQuery(), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("GetConnector")
            .WithSummary("The connector, its versions and what the live version can do.")
            .Produces<ConnectorDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/", async (CreateConnectorRequest request, ICommandHandler<CreateConnectorCommand, ConnectorCreatedDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new CreateConnectorCommand(request.Name, request.TemplateKey), ct))
                    .ToHttpResult(created => TypedResults.Created(RoutePrefix, created)))
            .RequireAuthorization(AuthorizationPolicies.ManageIntegration)
            .WithName("CreateConnector")
            .WithSummary("Set up the connector, optionally from a template; its first version is a draft.")
            .Produces<ConnectorCreatedDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/templates", async (IQueryHandler<ListConnectorTemplatesQuery, IReadOnlyList<ConnectorTemplateDto>> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ListConnectorTemplatesQuery(), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("ListConnectorTemplates")
            .WithSummary("Ready-made definitions a connector can start from.")
            .Produces<IReadOnlyList<ConnectorTemplateDto>>();

        group.MapGet("/operations", async (IQueryHandler<GetOperationContractsQuery, IReadOnlyList<OperationContractDto>> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new GetOperationContractsQuery(), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("GetOperationContracts")
            .WithSummary("The canonical contract: every operation with the JSON Schema of its input and output.")
            .Produces<IReadOnlyList<OperationContractDto>>();

        group.MapPost("/drafts", async (StartDraftRequest request, ICommandHandler<StartDraftCommand, DraftDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new StartDraftCommand(request.FromVersion), ct))
                    .ToHttpResult(draft => TypedResults.Created($"{RoutePrefix}/versions/{draft.Number}", draft)))
            .RequireAuthorization(AuthorizationPolicies.ManageIntegration)
            .WithName("StartDraft")
            .WithSummary("Open a draft copied from a version (by default the live one).")
            .Produces<DraftDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        var version = group.MapGroup("/versions/{number:int}");

        version.MapGet("/", async (int number, IQueryHandler<GetConnectorVersionQuery, ConnectorVersionDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new GetConnectorVersionQuery(number), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("GetConnectorVersion")
            .WithSummary("A version's definition with its problems, manifest and missing secrets.")
            .Produces<ConnectorVersionDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        version.MapPut("/definition", async (int number, SaveDraftRequest request, ICommandHandler<SaveDraftCommand, DraftDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new SaveDraftCommand(number, request.DefinitionRevision, request.Definition), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.ManageIntegration)
            .WithName("SaveDraft")
            .WithSummary("Replace a draft's definition. A tested draft goes back to draft.")
            .Produces<DraftDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        version.MapDelete("/", async (int number, ICommandHandler<DiscardDraftCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new DiscardDraftCommand(number), ct)).ToHttpResult())
            .RequireAuthorization(AuthorizationPolicies.ManageIntegration)
            .WithName("DiscardDraft")
            .WithSummary("Throw a draft away.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        version.MapPost("/test-runs", async (int number, RunTestRequest request, ICommandHandler<RunTestCommand, TestRunResultDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new RunTestCommand(number, request.OperationKey), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.ManageIntegration)
            .WithName("RunConnectorTest")
            .WithSummary("Run one operation, or all of them, against the live platform. A passing full run marks a draft Tested.")
            .Produces<TestRunResultDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        version.MapGet("/test-runs", async (
                int number, string? operationKey, int? limit, IQueryHandler<ListTestRunsQuery, IReadOnlyList<TestRun>> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ListTestRunsQuery(number, operationKey, limit ?? 10), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("ListConnectorTestRuns")
            .WithSummary("Recent test runs of a version, newest first.")
            .Produces<IReadOnlyList<TestRun>>();

        version.MapPost("/publish", async (int number, ICommandHandler<PublishVersionCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new PublishVersionCommand(number), ct)).ToHttpResult())
            .RequireAuthorization(AuthorizationPolicies.ManageIntegration)
            .WithName("PublishVersion")
            .WithSummary("Make a tested version the live one. It can never change again.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        version.MapPost("/rollback", async (int number, ICommandHandler<RollBackCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new RollBackCommand(number), ct)).ToHttpResult())
            .RequireAuthorization(AuthorizationPolicies.ManageIntegration)
            .WithName("RollBackToVersion")
            .WithSummary("Make an earlier published version the live one again.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
