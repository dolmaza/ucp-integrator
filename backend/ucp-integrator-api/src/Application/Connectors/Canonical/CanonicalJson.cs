using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Connectors.Canonical;

/// <summary>
/// The canonical models' JSON form. Binding is strict so a mapping mistake surfaces at test time, not at
/// checkout: required fields must be present, nulls only where the model allows them, and no unknown fields.
/// </summary>
public static partial class CanonicalJson
{
    public const string ContractViolationCode = "Canonical.ContractViolation";

    public static JsonSerializerOptions Options { get; } = Create(lenient: true);

    /// <summary>Without the lenient string reader, whose custom converter would hide the string type from the schema.</summary>
    private static readonly JsonSerializerOptions SchemaOptions = Create(lenient: false);

    private static readonly JsonSchemaExporterOptions ExporterOptions = new() { TreatNullObliviousAsNonNullable = true };

    public static JsonNode SchemaOf(Type type) => SchemaOptions.GetJsonSchemaAsNode(type, ExporterOptions);

    public static JsonNode? ToNode<T>(T value) => JsonSerializer.SerializeToNode(value, Options);

    public static Result<T> Bind<T>(JsonNode? node)
    {
        var bound = Bind(node, typeof(T));
        return bound.IsSuccess ? (T)bound.Value : Result.Failure<T>(bound.Error);
    }

    public static Result<object> Bind(JsonNode? node, Type type)
    {
        try
        {
            // Explicit: an Error is also an object, so a bare conditional would wrap it as a success value.
            return node.Deserialize(type, Options) is { } value
                ? Result.Success(value)
                : Result.Failure<object>(Error.Validation(ContractViolationCode, "Expected an object but the mapping produced nothing."));
        }
        catch (JsonException exception)
        {
            return Result.Failure<object>(Error.Validation(ContractViolationCode, Describe(exception)));
        }
    }

    private static string Describe(JsonException exception)
    {
        var message = ReaderPosition().Replace(exception.Message, string.Empty).Trim();
        return exception.Path is { Length: > 1 } path && !message.Contains(path, StringComparison.Ordinal)
            ? $"{message} (at {path})"
            : message;
    }

    private static JsonSerializerOptions Create(bool lenient)
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            RespectNullableAnnotations = true,
            RespectRequiredConstructorParameters = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        options.NumberHandling = lenient ? JsonNumberHandling.AllowReadingFromString : JsonNumberHandling.Strict;
        if (lenient)
        {
            options.Converters.Add(new LenientStringConverter());
        }

        options.MakeReadOnly();
        return options;
    }

    [GeneratedRegex(@"\s*\|?\s*(Path: \S+ \| )?LineNumber: \d+ \| BytePositionInLine: \d+\.?")]
    private static partial Regex ReaderPosition();
}
