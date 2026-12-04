using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Secrets.Commands.SetSecret;

internal sealed class SetSecretCommandHandler(IKeyVault vault) : ICommandHandler<SetSecretCommand>
{
    public async Task<Result> HandleAsync(SetSecretCommand command, CancellationToken cancellationToken)
    {
        await vault.SetSecretAsync(command.Name, command.Value, cancellationToken);
        return Result.Success();
    }
}
