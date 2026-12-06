using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Secrets.Commands.SetSecret;

internal sealed class SetSecretCommandHandler(IKeyVault vault) : ICommandHandler<SetSecretCommand>
{
    public async Task<Result> HandleAsync(SetSecretCommand command, CancellationToken cancellationToken)
    {
        if (command.Value is { } value)
        {
            await vault.SetSecretAsync(command.Name, value, cancellationToken);
        }

        if (command.AllowedHosts is not { } hosts)
        {
            return Result.Success();
        }

        var normalized = hosts.Select(h => SecretHosts.Normalize(h)!).Distinct(StringComparer.Ordinal).ToList();
        return await vault.BindSecretAsync(command.Name, normalized, cancellationToken) ? Result.Success() : Result.Failure(SecretErrors.NotFound);
    }
}
