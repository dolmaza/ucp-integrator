using UcpIntegrator.Api.Authorization;
using UcpIntegrator.Api.Endpoints.Secrets.Contracts;
using UcpIntegrator.Api.Extensions;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Secrets.Commands.DeleteSecret;
using UcpIntegrator.Application.Secrets.Commands.SetSecret;
using UcpIntegrator.Application.Secrets.Queries.ListSecrets;

namespace UcpIntegrator.Api.Endpoints.Secrets;

/// <summary>Vault-held credentials. Write-only: values go in, only names and change times come out.</summary>
internal sealed class SecretEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/admin/secrets").WithTags("Secrets");

        group.MapGet("/", async (IQueryHandler<ListSecretsQuery, IReadOnlyList<SecretMetadata>> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ListSecretsQuery(), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("ListSecrets")
            .WithSummary("Secret names and when they last changed; never their values.")
            .Produces<IReadOnlyList<SecretMetadata>>();

        group.MapPut("/{name}", async (string name, SetSecretRequest request, ICommandHandler<SetSecretCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new SetSecretCommand(name, request.Value), ct)).ToHttpResult())
            .RequireAuthorization(AuthorizationPolicies.ManageIntegration)
            .WithName("SetSecret")
            .WithSummary("Store or replace a secret.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapDelete("/{name}", async (string name, ICommandHandler<DeleteSecretCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new DeleteSecretCommand(name), ct)).ToHttpResult())
            .RequireAuthorization(AuthorizationPolicies.ManageIntegration)
            .WithName("DeleteSecret")
            .WithSummary("Delete a secret.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
