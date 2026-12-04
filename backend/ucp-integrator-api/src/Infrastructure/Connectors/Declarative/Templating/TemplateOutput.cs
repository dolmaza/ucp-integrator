using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace UcpIntegrator.Infrastructure.Connectors.Declarative.Templating;

/// <summary>
/// Reads a mapping template's text as a JSON value when it is one (<c>3450</c>, <c>true</c>, an object), and as
/// text otherwise, so templates can produce numbers and objects without quoting rules.
/// </summary>
internal static partial class TemplateOutput
{
    public static JsonNode? ToNode(string rendered)
    {
        var text = rendered.Trim();
        if (text.Length == 0)
        {
            return null;
        }

        try
        {
            return Normalize(JsonNode.Parse(text));
        }
        catch (JsonException)
        {
            return JsonValue.Create(text);
        }
    }

    /// <summary>Decimal arithmetic renders whole amounts as <c>3450.0</c>; canonical minor units are integers.</summary>
    private static JsonNode? Normalize(JsonNode? node)
    {
        switch (node)
        {
            case JsonValue value when value.GetValueKind() == JsonValueKind.Number && WholeDecimal().IsMatch(value.ToJsonString()):
                return JsonValue.Create(decimal.ToInt64(value.GetValue<decimal>()));
            case JsonObject obj:
                foreach (var key in obj.Select(p => p.Key).ToList())
                {
                    obj[key] = Normalize(obj[key]?.DeepClone());
                }

                return obj;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    array[i] = Normalize(array[i]?.DeepClone());
                }

                return array;
            default:
                return node;
        }
    }

    [GeneratedRegex(@"^-?\d{1,18}\.0+$")]
    private static partial Regex WholeDecimal();
}
