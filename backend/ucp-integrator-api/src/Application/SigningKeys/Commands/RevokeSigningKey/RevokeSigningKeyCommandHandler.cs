using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.SigningKeys;

namespace UcpIntegrator.Application.SigningKeys.Commands.RevokeSigningKey;

internal sealed class RevokeSigningKeyCommandHandler(
    ISigningKeyRepository keys, ISigningKeyMaterial material, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<RevokeSigningKeyCommand>
{
    public async Task<Result> HandleAsync(RevokeSigningKeyCommand command, CancellationToken cancellationToken)
    {
        if (await keys.GetAsync(command.KeyId, cancellationToken) is not { } key)
        {
            return Result.Failure(SigningKeyErrors.NotFound);
        }

        var revoked = key.Revoke(clock.GetUtcNow());
        if (revoked.IsFailure)
        {
            return revoked;
        }

        var saved = await unitOfWork.SaveChangesAsync(SigningKeyErrors.ChangedConcurrently, cancellationToken);
        if (saved.IsSuccess)
        {
            await material.DestroyAsync(key.Id, CancellationToken.None);
        }

        return saved;
    }
}
