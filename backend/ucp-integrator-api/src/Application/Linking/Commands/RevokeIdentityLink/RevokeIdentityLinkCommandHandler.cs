using UcpIntegrator.Application.Abstractions.Linking;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Application.Linking.Commands.RevokeIdentityLink;

/// <summary>Unlinks a shopper from the store's side: the agent's tokens stop working at once.</summary>
internal sealed class RevokeIdentityLinkCommandHandler(IIdentityLinkRepository links, IOAuthTokenStore tokens, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<RevokeIdentityLinkCommand>
{
    public async Task<Result> HandleAsync(RevokeIdentityLinkCommand command, CancellationToken cancellationToken)
    {
        var id = new IdentityLinkId(command.Id);
        if (await links.GetAsync(id, cancellationToken) is not { } link)
        {
            return Result.Failure(IdentityLinkingErrors.LinkNotFound);
        }

        link.Revoke("revoked_by_store", clock.GetUtcNow());
        await tokens.RevokeLinkTokensAsync(id, cancellationToken);
        return await unitOfWork.SaveChangesAsync(IdentityLinkingErrors.LinkNotFound, cancellationToken);
    }
}
