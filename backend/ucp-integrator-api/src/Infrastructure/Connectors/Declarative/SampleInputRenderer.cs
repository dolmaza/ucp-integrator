using System.Text.Json;
using System.Text.Json.Nodes;
using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Templating;

namespace UcpIntegrator.Infrastructure.Connectors.Declarative;

internal sealed class SampleInputRenderer(ScribanSandbox templates) : ISampleInputRenderer
{
    public const string ErrorCode = "SampleInput.Invalid";

    public Result<JsonObject> Render(string template, IReadOnlyDictionary<string, JsonNode> results, CancellationToken cancellationToken)
    {
        var scope = TemplateScope.Empty.With("results", ScriptValues.ObjectFrom(results.Select(r => KeyValuePair.Create(r.Key, (JsonNode?)r.Value))));
        var rendered = templates.Render(template, scope.ToGlobals(), cancellationToken);
        if (rendered.IsFailure)
        {
            return Result.Failure<JsonObject>(Error.Validation(ErrorCode, rendered.Error.Message));
        }

        try
        {
            return JsonNode.Parse(rendered.Value) is JsonObject input
                ? input
                : Error.Validation(ErrorCode, "The sample input must render to a JSON object.");
        }
        catch (JsonException exception)
        {
            return Error.Validation(ErrorCode, $"The sample input did not render to valid JSON: {exception.Message}");
        }
    }
}
