using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.SigningKeys.Commands.EnsureActiveSigningKey;

internal sealed class EnsureActiveSigningKeyCommandHandler(SigningKeyRotation rotation, IOptions<SigningKeyOptions> options)
    : ICommandHandler<EnsureActiveSigningKeyCommand>
{
    public async Task<Result> HandleAsync(EnsureActiveSigningKeyCommand command, CancellationToken cancellationToken)
    {
        var ensured = await rotation.RotateAsync(options.Value.RetiredKeyGrace, onlyIfNone: true, cancellationToken);

        // Two instances starting together: the other one's key won the unique slot, which is just as good.
        return ensured.IsSuccess || ensured.Error == Domain.SigningKeys.SigningKeyErrors.ChangedConcurrently ? Result.Success() : Result.Failure(ensured.Error);
    }
}
