using System.Text.Json;
using Dapper;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Domain.Connectors.Operations;
using UcpIntegrator.Infrastructure.Connectors.Declarative;
using UcpIntegrator.Infrastructure.Connectors.Persistence;

namespace UcpIntegrator.Infrastructure.Commerce;

/// <summary>Resolves the published connector version once per request and serves it through the canonical ports.</summary>
internal sealed class ActiveConnector(NpgsqlDataSource dataSource, ActiveDefinitionCache definitions, IOperationExecutor executor, IUpstreamCallRecorder upstream) : IActiveConnector
{
    private CommercePorts? _ports;
    private bool _resolved;

    public async Task<CommercePorts?> GetAsync(CancellationToken cancellationToken)
    {
        if (_resolved)
        {
            return _ports;
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var active = await connection.QuerySingleOrDefaultAsync<ActiveRecord>(new CommandDefinition(
            """
            select v.id, v.number, v.definition::text as definition
            from connectors c
            join connector_versions v on v.connector_id = c.id and v.number = c.active_version_number
            order by c.created_at
            limit 1
            """,
            cancellationToken: cancellationToken));

        _resolved = true;
        if (active is null)
        {
            return null;
        }

        var (definition, manifest) = definitions.GetOrParse(
            active.Id, () => JsonSerializer.Deserialize<ConnectorDefinition>(active.Definition, ConnectorJson.Options)!);
        var connector = new DeclarativeConnector(definition, executor, upstream);
        _ports = new CommercePorts(
            active.Number,
            manifest,
            connector,
            connector,
            connector,
            connector,
            manifest.Supports(OperationKeys.FulfillmentGetOptions) ? connector : null,
            manifest.Supports(OperationKeys.CustomerFindByPhone) ? connector : null,
            manifest.Supports(OperationKeys.OrderEventsPollChangedSince) ? connector : null);
        return _ports;
    }

    private sealed class ActiveRecord
    {
        public Guid Id { get; init; }

        public int Number { get; init; }

        public required string Definition { get; init; }
    }
}
