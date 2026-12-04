using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Secrets.Commands.DeleteSecret;

internal sealed class DeleteSecretCommandHandler(IKeyVault vault) : ICommandHandler<DeleteSecretCommand>
{
    public async Task<Result> HandleAsync(DeleteSecretCommand command, CancellationToken cancellationToken) =>
        await vault.DeleteSecretAsync(command.Name, cancellationToken) ? Result.Success() : Result.Failure(SecretErrors.NotFound);
}
