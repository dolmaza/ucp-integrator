using System.Collections.Concurrent;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Domain.Connectors.Manifest;

namespace UcpIntegrator.Infrastructure.Commerce;

/// <summary>Parsed definitions of published versions, which never change once published.</summary>
internal sealed class ActiveDefinitionCache
{
    private readonly ConcurrentDictionary<Guid, (ConnectorDefinition Definition, ConnectorManifest Manifest)> _parsed = new();

    public (ConnectorDefinition Definition, ConnectorManifest Manifest) GetOrParse(Guid versionId, Func<ConnectorDefinition> parse)
    {
        if (_parsed.TryGetValue(versionId, out var parsed))
        {
            return parsed;
        }

        if (_parsed.Count > 16)
        {
            _parsed.Clear();
        }

        var definition = parse();
        return _parsed.GetOrAdd(versionId, (definition, ConnectorManifest.From(definition)));
    }
}
