using System.Text.Json.Nodes;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Paths;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Templating;

namespace UcpIntegrator.Infrastructure.Connectors.Declarative.Mapping;

/// <summary>
/// Applies a <see cref="FieldMapping"/> tree to a response body. Fields that map to nothing are left out, so the
/// canonical contract (not the mapper) decides whether their absence is acceptable.
/// </summary>
internal sealed class ResponseMapper(JsonPathQuery paths, ScribanSandbox templates)
{
    public const string ErrorCode = "Mapping.Failed";

    /// <param name="scope">Already holds <c>root</c>, <c>input</c> and <c>vars</c>.</param>
    /// <param name="at">JSON Pointer of <paramref name="mapping"/> in the definition, for error messages.</param>
    public Result<JsonNode?> Map(FieldMapping mapping, JsonNode? body, TemplateScope scope, string at, CancellationToken cancellationToken) =>
        MapNode(mapping, body, scope, at, cancellationToken);

    private Result<JsonNode?> MapNode(FieldMapping mapping, JsonNode? item, TemplateScope scope, string at, CancellationToken cancellationToken) =>
        mapping.DetermineShape() switch
        {
            FieldMappingShape.Fields => MapFields(mapping, item, scope, at, cancellationToken),
            FieldMappingShape.List => MapList(mapping, item, scope, at, cancellationToken),
            FieldMappingShape.Value => MapValue(mapping, item, scope, at, cancellationToken),
            _ => Fail(at, "A mapping is either an object (fields) or a list (items), not both."),
        };

    private Result<JsonNode?> MapFields(FieldMapping mapping, JsonNode? item, TemplateScope scope, string at, CancellationToken cancellationToken)
    {
        var target = item;
        if (mapping.Path is { } path)
        {
            var selected = paths.Value(path, item);
            if (selected.IsFailure)
            {
                return Fail(at, selected.Error.Message);
            }

            target = selected.Value;
            if (target is null)
            {
                return Result.Success<JsonNode?>(null);
            }
        }

        var result = new JsonObject();
        foreach (var (name, child) in mapping.Fields!)
        {
            var mapped = MapNode(child, target, scope, $"{at}/fields/{name}", cancellationToken);
            if (mapped.IsFailure)
            {
                return mapped;
            }

            if (mapped.Value is not null)
            {
                result[name] = mapped.Value;
            }
        }

        return result;
    }

    private Result<JsonNode?> MapList(FieldMapping mapping, JsonNode? item, TemplateScope scope, string at, CancellationToken cancellationToken)
    {
        var items = paths.Items(mapping.Path!, item);
        if (items.IsFailure)
        {
            return Fail(at, items.Error.Message);
        }

        var result = new JsonArray();
        foreach (var element in items.Value)
        {
            var mapped = MapNode(mapping.Items!, element, scope, $"{at}/items", cancellationToken);
            if (mapped.IsFailure)
            {
                return mapped;
            }

            if (mapped.Value is not null)
            {
                result.Add(mapped.Value);
            }
        }

        return result;
    }

    private Result<JsonNode?> MapValue(FieldMapping mapping, JsonNode? item, TemplateScope scope, string at, CancellationToken cancellationToken)
    {
        JsonNode? value = null;
        if (mapping.Path is { } path)
        {
            var selected = paths.Value(path, item);
            if (selected.IsFailure)
            {
                return Fail(at, selected.Error.Message);
            }

            value = selected.Value;
        }

        if (mapping.Template is not { } template)
        {
            return Result.Success(value);
        }

        var globals = scope.With("item", ScriptValues.From(item)).With("value", ScriptValues.From(value)).ToGlobals();
        var rendered = templates.Render(template, globals, cancellationToken);
        return rendered.IsSuccess ? Result.Success(TemplateOutput.ToNode(rendered.Value)) : Fail(at, rendered.Error.Message);
    }

    private static Result<JsonNode?> Fail(string at, string message) =>
        Result.Failure<JsonNode?>(Error.Validation(ErrorCode, $"At {at}: {message}"));
}
