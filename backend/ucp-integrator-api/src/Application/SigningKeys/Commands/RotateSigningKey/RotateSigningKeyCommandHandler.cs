using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.SigningKeys.Dtos;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.SigningKeys.Commands.RotateSigningKey;

internal sealed class RotateSigningKeyCommandHandler(SigningKeyRotation rotation, IOptions<SigningKeyOptions> options)
    : ICommandHandler<RotateSigningKeyCommand, SigningKeyDto>
{
    public async Task<Result<SigningKeyDto>> HandleAsync(RotateSigningKeyCommand command, CancellationToken cancellationToken)
    {
        var rotated = await rotation.RotateAsync(options.Value.RetiredKeyGrace, onlyIfNone: false, cancellationToken);
        return rotated.IsFailure ? rotated.Error : SigningKeyDto.From(rotated.Value!);
    }
}
