using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Application.Linking.Dtos;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Application.Linking.Commands.UpdateOAuthClient;

internal sealed class UpdateOAuthClientCommandHandler(IOAuthClientRepository clients, IUnitOfWork unitOfWork, OAuthClientLookup lookup, TimeProvider clock)
    : ICommandHandler<UpdateOAuthClientCommand, OAuthClientDto>
{
    public async Task<Result<OAuthClientDto>> HandleAsync(UpdateOAuthClientCommand command, CancellationToken cancellationToken)
    {
        var id = new OAuthClientId(command.Id);
        if (await clients.GetAsync(id, cancellationToken) is not { } client)
        {
            return IdentityLinkingErrors.ClientNotFound;
        }

        if (client.Revision != command.Revision)
        {
            return IdentityLinkingErrors.ClientChangedConcurrently;
        }

        var now = clock.GetUtcNow();
        var updated = client.Update(command.Name, command.RedirectUris ?? [], now);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        if (command.Disabled)
        {
            client.Disable(now);
        }
        else
        {
            client.Enable(now);
        }

        var saved = await unitOfWork.SaveChangesAsync(IdentityLinkingErrors.ClientChangedConcurrently, cancellationToken);
        return saved.IsFailure ? saved.Error : (await lookup.GetAsync(id, cancellationToken))!;
    }
}
