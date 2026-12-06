using System.Security.Claims;
using UcpIntegrator.Api.Authorization;
using UcpIntegrator.Api.Endpoints.Secrets.Contracts;
using UcpIntegrator.Api.Extensions;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Secrets.Commands.DeleteSecret;
using UcpIntegrator.Application.Secrets.Commands.SetSecret;
using UcpIntegrator.Application.Secrets.Queries.ListSecrets;

namespace UcpIntegrator.Api.Endpoints.Secrets;

/// <summary>
/// Vault-held credentials. Write-only: values go in, only names, change times and allowed hosts come out. A secret
/// reaches a connector only for the hosts an admin bound it to.
/// </summary>
internal sealed class SecretEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/admin/secrets").WithTags("Secrets");

        group.MapGet("/", async (IQueryHandler<ListSecretsQuery, IReadOnlyList<SecretMetadata>> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ListSecretsQuery(), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("ListSecrets")
            .WithSummary("Secret names, when they last changed and the hosts they may be sent to; never their values.")
            .Produces<IReadOnlyList<SecretMetadata>>();

        group.MapPut("/{name}", async (
                string name, SetSecretRequest request, ClaimsPrincipal user, ICommandHandler<SetSecretCommand> handler, CancellationToken ct) =>
            {
                // Whoever names the hosts a secret may go to can have it sent to their own server, which is reading it.
                if (request.AllowedHosts is not null && !user.IsInRole(AdminRoles.Admin))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status403Forbidden, title: "Forbidden",
                        detail: "Only an admin sets the hosts a secret may be sent to.");
                }

                return (await handler.HandleAsync(new SetSecretCommand(name, request.Value, request.AllowedHosts), ct)).ToHttpResult();
            })
            .RequireAuthorization(AuthorizationPolicies.ManageIntegration)
            .WithName("SetSecret")
            .WithSummary("Store or replace a secret's value, and (admin only) the hosts a connector may send it to.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/{name}", async (string name, ICommandHandler<DeleteSecretCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new DeleteSecretCommand(name), ct)).ToHttpResult())
            .RequireAuthorization(AuthorizationPolicies.ManageIntegration)
            .WithName("DeleteSecret")
            .WithSummary("Delete a secret.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
