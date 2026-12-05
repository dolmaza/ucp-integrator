using UcpIntegrator.Domain.Connectors;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Domain.Connectors.Manifest;

namespace UcpIntegrator.Application.Connectors.Dtos;

/// <param name="DefinitionRevision">Send it back when saving, so an edit can't silently overwrite a newer one.</param>
/// <param name="MissingSecrets">Vault entries the definition names that have no value yet.</param>
public sealed record ConnectorVersionDto(
    int Number,
    ConnectorVersionStatus Status,
    bool IsActive,
    int? BasedOn,
    int DefinitionRevision,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? TestedAt,
    DateTimeOffset? PublishedAt,
    ConnectorDefinition Definition,
    IReadOnlyList<DefinitionProblem> Problems,
    ConnectorManifest Manifest,
    IReadOnlyList<string> MissingSecrets);
