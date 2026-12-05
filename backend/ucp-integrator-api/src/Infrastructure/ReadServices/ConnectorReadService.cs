using System.Text.Json;
using Dapper;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Application.Connectors.Dtos;
using UcpIntegrator.Application.Connectors.Testing;
using UcpIntegrator.Domain.Connectors;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Infrastructure.Connectors.Persistence;
using UcpIntegrator.Infrastructure.Security.Pii;

namespace UcpIntegrator.Infrastructure.ReadServices;

internal sealed class ConnectorReadService(NpgsqlDataSource dataSource, PiiProtector pii) : IConnectorReadService
{
    private const string VersionColumns = """
        v.id, v.number, v.status, v.based_on, v.created_at, v.updated_at, v.tested_at, v.published_at,
        v.definition_revision, coalesce(v.number = c.active_version_number, false) as is_active
        """;

    public async Task<ConnectorRow?> GetConnectorAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var connector = await connection.QuerySingleOrDefaultAsync<ConnectorRecord>(new CommandDefinition(
            """
            select c.id, c.name, c.revision, c.active_version_number, c.created_at, v.definition::text as active_definition
            from connectors c
            left join connector_versions v on v.connector_id = c.id and v.number = c.active_version_number
            order by c.created_at
            limit 1
            """,
            cancellationToken: cancellationToken));
        if (connector is null)
        {
            return null;
        }

        var versions = await connection.QueryAsync<VersionRecord>(new CommandDefinition(
            $"select {VersionColumns} from connector_versions v join connectors c on c.id = v.connector_id where c.id = @Id order by v.number desc",
            new { connector.Id },
            cancellationToken: cancellationToken));

        return new ConnectorRow(
            connector.Id,
            connector.Name,
            connector.Revision,
            connector.ActiveVersionNumber,
            connector.CreatedAt,
            [.. versions.Select(v => v.ToSummary())],
            connector.ActiveDefinition is { } json ? ReadDefinition(json) : null);
    }

    public async Task<VersionRow?> GetVersionAsync(int number, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var version = await connection.QuerySingleOrDefaultAsync<VersionRecord>(new CommandDefinition(
            $"select {VersionColumns}, v.definition::text as definition from connector_versions v join connectors c on c.id = v.connector_id where v.number = @number",
            new { number },
            cancellationToken: cancellationToken));
        return version is null ? null : new VersionRow(version.ToSummary(), version.DefinitionRevision, ReadDefinition(version.Definition!));
    }

    public async Task<IReadOnlyList<TestRun>> ListTestRunsAsync(int versionNumber, string? operationKey, int limit, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var runs = await connection.QueryAsync<TestRunRecord>(new CommandDefinition(
            """
            select r.id, r.version_id, r.version_number, r.definition_revision, r.kind, r.passed, r.started_at, r.finished_at,
                   r.results
            from connector_test_runs r
            join connector_versions v on v.id = r.version_id
            where v.number = @versionNumber and (@operationKey::text is null or @operationKey = any(r.operation_keys))
            order by r.started_at desc
            limit @limit
            """,
            new { versionNumber, operationKey, limit },
            cancellationToken: cancellationToken));

        return [.. runs.Select(r => new TestRun(
            r.Id,
            r.VersionId,
            r.VersionNumber,
            r.DefinitionRevision,
            Enum.Parse<TestRunKind>(r.Kind, ignoreCase: true),
            r.Passed,
            r.StartedAt,
            r.FinishedAt,
            OpenResults(r.Results)))];
    }

    /// <summary>Results that no longer open (another master key) read as none rather than failing the list.</summary>
    private List<OperationTestResult> OpenResults(string sealedResults) =>
        pii.Open(sealedResults, TestRunStore.ResultsPurpose) is { } json
            ? JsonSerializer.Deserialize<List<OperationTestResult>>(json, ConnectorJson.Options) ?? []
            : [];

    private static ConnectorDefinition ReadDefinition(string json) =>
        JsonSerializer.Deserialize<ConnectorDefinition>(json, ConnectorJson.Options)!;

    private sealed class ConnectorRecord
    {
        public Guid Id { get; init; }

        public required string Name { get; init; }

        public int Revision { get; init; }

        public int? ActiveVersionNumber { get; init; }

        public DateTimeOffset CreatedAt { get; init; }

        public string? ActiveDefinition { get; init; }
    }

    private sealed class TestRunRecord
    {
        public Guid Id { get; init; }

        public Guid VersionId { get; init; }

        public int VersionNumber { get; init; }

        public int DefinitionRevision { get; init; }

        public required string Kind { get; init; }

        public bool Passed { get; init; }

        public DateTimeOffset StartedAt { get; init; }

        public DateTimeOffset FinishedAt { get; init; }

        public required string Results { get; init; }
    }

    private sealed class VersionRecord
    {
        public Guid Id { get; init; }

        public int Number { get; init; }

        public required string Status { get; init; }

        public int? BasedOn { get; init; }

        public DateTimeOffset CreatedAt { get; init; }

        public DateTimeOffset UpdatedAt { get; init; }

        public DateTimeOffset? TestedAt { get; init; }

        public DateTimeOffset? PublishedAt { get; init; }

        public int DefinitionRevision { get; init; }

        public bool IsActive { get; init; }

        public string? Definition { get; init; }

        public VersionSummaryDto ToSummary() => new(
            Number, Enum.Parse<ConnectorVersionStatus>(Status), IsActive, BasedOn, CreatedAt, UpdatedAt, TestedAt, PublishedAt);
    }
}
