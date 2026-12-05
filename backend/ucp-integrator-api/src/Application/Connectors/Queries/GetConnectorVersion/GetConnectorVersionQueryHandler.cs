using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Connectors.Dtos;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Connectors.Diagnostics;
using UcpIntegrator.Domain.Connectors;

namespace UcpIntegrator.Application.Connectors.Queries.GetConnectorVersion;

internal sealed class GetConnectorVersionQueryHandler(IConnectorReadService reads, DefinitionDiagnostics diagnostics, IKeyVault vault)
    : IQueryHandler<GetConnectorVersionQuery, ConnectorVersionDto>
{
    public async Task<Result<ConnectorVersionDto>> HandleAsync(GetConnectorVersionQuery query, CancellationToken cancellationToken)
    {
        if (await reads.GetVersionAsync(query.Number, cancellationToken) is not { } row)
        {
            return ConnectorErrors.VersionNotFound;
        }

        var stored = (await vault.ListSecretsAsync(cancellationToken)).Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        string[] referenced = row.Definition.Auth.SecretRef is { Length: > 0 } secret ? [secret] : [];
        var summary = row.Summary;

        return new ConnectorVersionDto(
            summary.Number,
            summary.Status,
            summary.IsActive,
            summary.BasedOn,
            row.DefinitionRevision,
            summary.CreatedAt,
            summary.UpdatedAt,
            summary.TestedAt,
            summary.PublishedAt,
            row.Definition,
            diagnostics.Find(row.Definition),
            row.Definition.DeriveManifest(),
            [.. referenced.Where(name => !stored.Contains(name))]);
    }
}
