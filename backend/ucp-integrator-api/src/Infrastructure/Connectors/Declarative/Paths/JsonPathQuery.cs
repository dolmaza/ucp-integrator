using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Json.Path;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Infrastructure.Connectors.Declarative.Paths;

/// <summary>RFC 9535 JSONPath over a response; parsed paths are cached since definitions repeat them on every call.</summary>
internal sealed class JsonPathQuery
{
    public const string SyntaxErrorCode = "JsonPath.Syntax";

    private const int CachedPaths = 4096;

    private readonly ConcurrentDictionary<string, JsonPath> _parsed = new(StringComparer.Ordinal);

    public Result<JsonPath> Parse(string path)
    {
        if (_parsed.TryGetValue(path, out var cached))
        {
            return cached;
        }

        if (!JsonPath.TryParse(path, out var parsed) || parsed is null)
        {
            return Error.Validation(SyntaxErrorCode, $"'{path}' is not valid JSONPath (RFC 9535); paths start with $.");
        }

        if (_parsed.Count < CachedPaths)
        {
            _parsed.TryAdd(path, parsed);
        }

        return parsed;
    }

    /// <summary>
    /// A singular path (<c>$.total</c>) gives its node or null; a path that can match many (<c>$.items[*].id</c>)
    /// gives an array of every match.
    /// </summary>
    public Result<JsonNode?> Value(string path, JsonNode? scope)
    {
        var parsed = Parse(path);
        if (parsed.IsFailure)
        {
            return Result.Failure<JsonNode?>(parsed.Error);
        }

        var matches = parsed.Value.Evaluate(scope).Matches.Select(m => m.Value?.DeepClone()).ToList();
        return parsed.Value.IsSingular
            ? Result.Success(matches.FirstOrDefault())
            : Result.Success<JsonNode?>(new JsonArray([.. matches]));
    }

    /// <summary>Every node the path matches; a single match that is an array stands for its elements.</summary>
    public Result<IReadOnlyList<JsonNode?>> Items(string path, JsonNode? scope)
    {
        var parsed = Parse(path);
        if (parsed.IsFailure)
        {
            return Result.Failure<IReadOnlyList<JsonNode?>>(parsed.Error);
        }

        var matches = parsed.Value.Evaluate(scope).Matches.Select(m => m.Value).ToList();
        IReadOnlyList<JsonNode?> items = matches is [JsonArray array] ? [.. array] : matches;
        return Result.Success(items);
    }
}
