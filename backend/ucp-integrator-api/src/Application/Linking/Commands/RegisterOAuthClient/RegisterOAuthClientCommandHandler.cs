using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Application.Linking.Dtos;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Agents;
using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Application.Linking.Commands.RegisterOAuthClient;

internal sealed class RegisterOAuthClientCommandHandler(
    IOAuthClientRepository clients, IAgentRepository agents, IUnitOfWork unitOfWork, OAuthClientLookup lookup, TimeProvider clock)
    : ICommandHandler<RegisterOAuthClientCommand, OAuthClientCredentialsDto>
{
    public async Task<Result<OAuthClientCredentialsDto>> HandleAsync(RegisterOAuthClientCommand command, CancellationToken cancellationToken)
    {
        if (await agents.GetAsync(new AgentId(command.AgentId), cancellationToken) is null)
        {
            return AgentErrors.NotFound;
        }

        var secret = command.Confidential ? LinkingCrypto.NewSecret(LinkingCrypto.ClientSecretPrefix) : null;
        var registered = OAuthClient.Register(
            new AgentId(command.AgentId), command.Name, command.RedirectUris ?? [], command.Confidential,
            secret is null ? null : LinkingCrypto.Sha256Hex(secret), clock.GetUtcNow());
        if (registered.IsFailure)
        {
            return registered.Error;
        }

        clients.Add(registered.Value);
        var saved = await unitOfWork.SaveChangesAsync(IdentityLinkingErrors.ClientChangedConcurrently, cancellationToken);
        if (saved.IsFailure)
        {
            return saved.Error;
        }

        var dto = await lookup.GetAsync(registered.Value.Id, cancellationToken);
        return new OAuthClientCredentialsDto(dto!, secret);
    }
}
