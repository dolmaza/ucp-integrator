using System.Buffers.Text;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace UcpIntegrator.Application.Ap2;

/// <summary>A JWS in compact serialization (RFC 7515 §7.1), parsed but not verified.</summary>
internal sealed record CompactJws(string HeaderSegment, string PayloadSegment, JsonObject Header, byte[] Payload, byte[] Signature)
{
    /// <summary>What the signature covers: <c>header.payload</c>, as ASCII.</summary>
    public byte[] SigningInput => Encoding.ASCII.GetBytes(HeaderSegment + "." + PayloadSegment);

    public string? Algorithm => Text(Header, "alg");

    public string? KeyId => Text(Header, "kid");

    public string? Type => Text(Header, "typ");

    public static CompactJws? Parse(string value)
    {
        var parts = value.Split('.');
        if (parts.Length != 3 || parts[0].Length == 0 || parts[2].Length == 0)
        {
            return null;
        }

        var header = DecodeObject(parts[0]);
        var payload = Decode(parts[1]);
        var signature = Decode(parts[2]);
        return header is null || payload is null || signature is null ? null : new CompactJws(parts[0], parts[1], header, payload, signature);
    }

    /// <returns>The payload as a JSON object, or null when it is not one.</returns>
    public JsonObject? PayloadObject() => ParseObject(Payload);

    public static byte[]? Decode(string segment)
    {
        try
        {
            return Base64Url.DecodeFromChars(segment);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    public static JsonObject? DecodeObject(string segment) => Decode(segment) is { } bytes ? ParseObject(bytes) : null;

    /// <summary>A JSON number as a whole number, however the node holds it (parsed, or built in memory).</summary>
    public static bool TryInteger(JsonNode? node, out long value)
    {
        value = 0;
        if (node is not JsonValue number || number.GetValueKind() != JsonValueKind.Number)
        {
            return false;
        }

        if (number.TryGetValue(out value) || (number.TryGetValue<int>(out var small) && (value = small) == small))
        {
            return true;
        }

        if (number.TryGetValue<double>(out var real) && real == Math.Floor(real) && Math.Abs(real) < 9.2e18)
        {
            value = (long)real;
            return true;
        }

        return false;
    }

    public static string? Text(JsonObject obj, string name) =>
        obj[name] is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;

    /// <summary>Duplicate member names are refused: two readers could otherwise see two different claims.</summary>
    public static readonly JsonDocumentOptions StrictJson = new() { AllowDuplicateProperties = false, MaxDepth = 64 };

    public static JsonNode? ParseJson(string text)
    {
        try
        {
            return JsonNode.Parse(text, documentOptions: StrictJson);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonObject? ParseObject(byte[] bytes)
    {
        try
        {
            return JsonNode.Parse(bytes, documentOptions: StrictJson) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
