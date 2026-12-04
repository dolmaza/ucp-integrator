using System.Text.Json;
using System.Text.Json.Serialization;

namespace UcpIntegrator.Infrastructure.Connectors.Persistence;

/// <summary>How definitions and test results are stored as jsonb; the same shape the admin API speaks.</summary>
internal static class ConnectorJson
{
    public static JsonSerializerOptions Options { get; } = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
