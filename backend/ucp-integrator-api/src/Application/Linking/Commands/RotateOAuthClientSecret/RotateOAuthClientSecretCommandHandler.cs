using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Application.Linking.Dtos;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Application.Linking.Commands.RotateOAuthClientSecret;

/// <summary>Replaces a confidential client's secret at once; the old one stops working. Tokens already issued stay valid.</summary>
internal sealed class RotateOAuthClientSecretCommandHandler(IOAuthClientRepository clients, IUnitOfWork unitOfWork, OAuthClientLookup lookup, TimeProvider clock)
    : ICommandHandler<RotateOAuthClientSecretCommand, OAuthClientCredentialsDto>
{
    public async Task<Result<OAuthClientCredentialsDto>> HandleAsync(RotateOAuthClientSecretCommand command, CancellationToken cancellationToken)
    {
        var id = new OAuthClientId(command.Id);
        if (await clients.GetAsync(id, cancellationToken) is not { } client)
        {
            return IdentityLinkingErrors.ClientNotFound;
        }

        var secret = LinkingCrypto.NewSecret(LinkingCrypto.ClientSecretPrefix);
        var rotated = client.RotateSecret(LinkingCrypto.Sha256Hex(secret), clock.GetUtcNow());
        if (rotated.IsFailure)
        {
            return rotated.Error;
        }

        var saved = await unitOfWork.SaveChangesAsync(IdentityLinkingErrors.ClientChangedConcurrently, cancellationToken);
        return saved.IsFailure ? saved.Error : new OAuthClientCredentialsDto((await lookup.GetAsync(id, cancellationToken))!, secret);
    }
}
