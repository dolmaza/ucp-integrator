using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Secrets.Queries.ListSecrets;

/// <summary>Names and change times only: secret values never leave the vault through the API.</summary>
internal sealed class ListSecretsQueryHandler(IKeyVault vault) : IQueryHandler<ListSecretsQuery, IReadOnlyList<SecretMetadata>>
{
    public async Task<Result<IReadOnlyList<SecretMetadata>>> HandleAsync(ListSecretsQuery query, CancellationToken cancellationToken) =>
        Result.Success(await vault.ListSecretsAsync(cancellationToken));
}
