using UcpIntegrator.Api.Authorization;
using UcpIntegrator.Api.Endpoints.Security.Contracts;
using UcpIntegrator.Api.Extensions;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Security.Commands.UpdateSecurityPolicy;
using UcpIntegrator.Application.Security.Dtos;
using UcpIntegrator.Application.Security.MasterKey;
using UcpIntegrator.Application.Security.Queries.GetSecurityPolicy;
using UcpIntegrator.Application.SigningKeys.Commands.RevokeSigningKey;
using UcpIntegrator.Application.SigningKeys.Commands.RotateSigningKey;
using UcpIntegrator.Application.SigningKeys.Dtos;
using UcpIntegrator.Application.SigningKeys.Queries.ListSigningKeys;

namespace UcpIntegrator.Api.Endpoints.Security;

/// <summary>The security policy and the gateway's own signing keys. Changing either is for Admins only.</summary>
internal sealed class SecurityEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var policy = app.MapGroup("/admin/security-policy").WithTags("Security");
        policy.MapGet("/", async (IQueryHandler<GetSecurityPolicyQuery, SecurityPolicyDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new GetSecurityPolicyQuery(), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("GetSecurityPolicy")
            .WithSummary("Whether requests must be signed, what new agents get, the default rate limit and data retention.")
            .Produces<SecurityPolicyDto>();
        policy.MapPut("/", async (UpdateSecurityPolicyRequest request, ICommandHandler<UpdateSecurityPolicyCommand, SecurityPolicyDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(
                    new UpdateSecurityPolicyCommand(
                        request.Revision, request.RequireSignedRequests, request.NewAgentStatus, request.DefaultRateLimitPerMinute, request.DataRetentionDays),
                    ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.ManageSecurity)
            .WithName("UpdateSecurityPolicy")
            .WithSummary("Save the security policy.")
            .Produces<SecurityPolicyDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        var keys = app.MapGroup("/admin/signing-keys").WithTags("Security");
        keys.MapGet("/", async (IQueryHandler<ListSigningKeysQuery, IReadOnlyList<SigningKeyDto>> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ListSigningKeysQuery(), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("ListSigningKeys")
            .WithSummary("The gateway's signing keys, newest first; public halves only.")
            .Produces<IReadOnlyList<SigningKeyDto>>();
        keys.MapPost("/rotate", async (ICommandHandler<RotateSigningKeyCommand, SigningKeyDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new RotateSigningKeyCommand(), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.ManageSecurity)
            .WithName("RotateSigningKey")
            .WithSummary("Generate a new active key; the current one stays published through its grace period.")
            .Produces<SigningKeyDto>()
            .ProducesProblem(StatusCodes.Status409Conflict);
        keys.MapPost("/{keyId}/revoke", async (string keyId, ICommandHandler<RevokeSigningKeyCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new RevokeSigningKeyCommand(keyId), ct)).ToHttpResult())
            .RequireAuthorization(AuthorizationPolicies.ManageSecurity)
            .WithName("RevokeSigningKey")
            .WithSummary("Withdraw a retired key from the profile at once.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        var masterKey = app.MapGroup("/admin/master-key").WithTags("Security").RequireAuthorization(AuthorizationPolicies.ManageSecurity);
        masterKey.MapGet("/", async (IQueryHandler<GetMasterKeyStatusQuery, MasterKeyStatus> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new GetMasterKeyStatusQuery(), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("GetMasterKeyStatus")
            .WithSummary("Which master key seals what, by key id, and how many values are still under a previous key. Admins only.")
            .Produces<MasterKeyStatus>();
        masterKey.MapPost("/reseal", async (ICommandHandler<ResealUnderCurrentKeyCommand, ResealReport> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ResealUnderCurrentKeyCommand(), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("ResealUnderCurrentKey")
            .WithSummary("Seal again under the current master key everything a previous key sealed (the rotation runbook's middle step). Safe to repeat. Admins only.")
            .Produces<ResealReport>();
    }
}
