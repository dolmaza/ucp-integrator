using UcpIntegrator.Api.Authorization;
using UcpIntegrator.Api.Endpoints.Identity.Contracts;
using UcpIntegrator.Api.Extensions;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Sms;
using UcpIntegrator.Application.Linking.Commands.RegisterOAuthClient;
using UcpIntegrator.Application.Linking.Commands.RevokeIdentityLink;
using UcpIntegrator.Application.Linking.Commands.RotateOAuthClientSecret;
using UcpIntegrator.Application.Linking.Commands.SendTestSms;
using UcpIntegrator.Application.Linking.Commands.UpdateIdentityLinkingSettings;
using UcpIntegrator.Application.Linking.Commands.UpdateOAuthClient;
using UcpIntegrator.Application.Linking.Dtos;
using UcpIntegrator.Application.Linking.Queries.GetIdentityLinkingSettings;
using UcpIntegrator.Application.Linking.Queries.ListIdentityLinks;
using UcpIntegrator.Application.Linking.Queries.ListOAuthClients;

namespace UcpIntegrator.Api.Endpoints.Identity;

/// <summary>Identity linking in the console: settings and SMS, OAuth clients, linked identities. Changes are for Admins only.</summary>
internal sealed class IdentityLinkingEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/admin/identity-linking").WithTags("Identity linking");

        group.MapGet("/", async (IQueryHandler<GetIdentityLinkingSettingsQuery, IdentityLinkingSettingsDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new GetIdentityLinkingSettingsQuery(), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("GetIdentityLinkingSettings")
            .WithSummary("Identity linking settings and whether agents are offered it now.")
            .Produces<IdentityLinkingSettingsDto>();

        group.MapPut("/", async (
                    UpdateIdentityLinkingSettingsRequest request,
                    ICommandHandler<UpdateIdentityLinkingSettingsCommand, IdentityLinkingSettingsDto> handler,
                    CancellationToken ct) =>
                (await handler.HandleAsync(
                    new UpdateIdentityLinkingSettingsCommand(
                        request.Revision, request.Enabled, request.SmsSender, request.Otp, request.Tokens, request.NotifySavedCardCharges, request.EmailSender,
                        request.MaxSmsPerHour, request.AllowedCountryCodes),
                    ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.ManageIdentityLinking)
            .WithName("UpdateIdentityLinkingSettings")
            .WithSummary("Save the identity linking settings.")
            .Produces<IdentityLinkingSettingsDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/test-sms", async (SendTestSmsRequest request, ICommandHandler<SendTestSmsCommand, SmsReceipt> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new SendTestSmsCommand(request.Phone, request.Locale), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.ManageIdentityLinking)
            .WithName("SendTestSms")
            .WithSummary("Text a test message through Brevo with the saved sender.")
            .Produces<SmsReceipt>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/clients", async (IQueryHandler<ListOAuthClientsQuery, IReadOnlyList<OAuthClientDto>> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ListOAuthClientsQuery(), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("ListOAuthClients")
            .WithSummary("The agents' OAuth clients.")
            .Produces<IReadOnlyList<OAuthClientDto>>();

        group.MapPost("/clients", async (
                    RegisterOAuthClientRequest request, ICommandHandler<RegisterOAuthClientCommand, OAuthClientCredentialsDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new RegisterOAuthClientCommand(request.AgentId, request.Name, request.RedirectUris, request.Confidential), ct))
                .ToHttpResult(created => TypedResults.Created($"/admin/identity-linking/clients/{created.Client.Id}", created)))
            .RequireAuthorization(AuthorizationPolicies.ManageIdentityLinking)
            .WithName("RegisterOAuthClient")
            .WithSummary("Register an OAuth client for an agent. A confidential client's secret is returned once.")
            .Produces<OAuthClientCredentialsDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/clients/{id:guid}", async (
                    Guid id, UpdateOAuthClientRequest request, ICommandHandler<UpdateOAuthClientCommand, OAuthClientDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new UpdateOAuthClientCommand(id, request.Revision, request.Name, request.RedirectUris, request.Disabled), ct))
                .ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.ManageIdentityLinking)
            .WithName("UpdateOAuthClient")
            .WithSummary("Rename a client, change its redirect URIs, or disable it (its links stop working).")
            .Produces<OAuthClientDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/clients/{id:guid}/rotate-secret", async (
                    Guid id, ICommandHandler<RotateOAuthClientSecretCommand, OAuthClientCredentialsDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new RotateOAuthClientSecretCommand(id), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.ManageIdentityLinking)
            .WithName("RotateOAuthClientSecret")
            .WithSummary("Replace a confidential client's secret; the old one stops working at once. The new one is returned once.")
            .Produces<OAuthClientCredentialsDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/links", async (bool? includeRevoked, IQueryHandler<ListIdentityLinksQuery, IReadOnlyList<IdentityLinkDto>> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new ListIdentityLinksQuery(includeRevoked ?? false), ct)).ToHttpResult(TypedResults.Ok))
            .WithName("ListIdentityLinks")
            .WithSummary("Linked identities, newest first; phone numbers masked.")
            .Produces<IReadOnlyList<IdentityLinkDto>>();

        group.MapPost("/links/{id:guid}/revoke", async (Guid id, ICommandHandler<RevokeIdentityLinkCommand> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new RevokeIdentityLinkCommand(id), ct)).ToHttpResult())
            .RequireAuthorization(AuthorizationPolicies.ManageIdentityLinking)
            .WithName("RevokeIdentityLink")
            .WithSummary("Unlink an identity: its tokens stop working at once.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
