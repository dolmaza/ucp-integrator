using System.Text.Json;
using System.Text.Json.Nodes;
using Scriban.Runtime;

namespace UcpIntegrator.Infrastructure.Connectors.Declarative.Templating;

/// <summary>Turns JSON into plain Scriban values (objects, arrays, text, numbers) so templates see data and nothing else.</summary>
internal static class ScriptValues
{
    public static object? From(JsonNode? node) => node switch
    {
        null => null,
        JsonObject obj => ObjectFrom(obj),
        JsonArray array => ArrayFrom(array),
        JsonValue value => value.GetValueKind() switch
        {
            JsonValueKind.String => value.GetValue<string>(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Number => NumberFrom(value),
            _ => null,
        },
        _ => null,
    };

    public static ScriptObject ObjectFrom(IEnumerable<KeyValuePair<string, JsonNode?>> members)
    {
        var result = new ScriptObject();
        foreach (var (key, child) in members)
        {
            result.SetValue(key, From(child), readOnly: false);
        }

        return result;
    }

    public static ScriptObject ObjectFrom(IReadOnlyDictionary<string, string> values)
    {
        var result = new ScriptObject();
        foreach (var (key, value) in values)
        {
            result.SetValue(key, value, readOnly: false);
        }

        return result;
    }

    private static ScriptArray ArrayFrom(JsonArray array)
    {
        var result = new ScriptArray();
        foreach (var item in array)
        {
            result.Add(From(item));
        }

        return result;
    }

    private static object NumberFrom(JsonValue value) =>
        value.TryGetValue<long>(out var integer) ? integer
        : value.TryGetValue<decimal>(out var exact) ? exact
        : value.GetValue<double>();
}
