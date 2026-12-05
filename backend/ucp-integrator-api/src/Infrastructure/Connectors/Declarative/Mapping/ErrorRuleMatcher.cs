using System.Text.Json;
using System.Text.Json.Nodes;
using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Paths;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Templating;

namespace UcpIntegrator.Infrastructure.Connectors.Declarative.Mapping;

/// <summary>
/// Decides whether a response is a failure and which canonical error it is. The first matching rule wins; a
/// non-2xx status that no rule claims falls back to the error its status implies.
/// </summary>
internal sealed class ErrorRuleMatcher(JsonPathQuery paths, ScribanSandbox templates)
{
    /// <returns>The failure, or <c>null</c> when the response is a success to be mapped.</returns>
    public Result<OperationFailure?> Match(
        IReadOnlyList<ErrorRule> rules, int status, JsonNode? body, TemplateScope scope, CancellationToken cancellationToken)
    {
        foreach (var rule in rules.Where(r => StatusMatches(r.Status, status)))
        {
            if (rule.When is { } condition)
            {
                var holds = Holds(condition, body);
                if (holds.IsFailure)
                {
                    return Result.Failure<OperationFailure?>(holds.Error);
                }

                if (!holds.Value)
                {
                    continue;
                }
            }

            var message = $"The platform answered {status}.";
            if (rule.Message is { } template)
            {
                var rendered = templates.Render(template, scope.With("status", status).ToGlobals(), cancellationToken);
                if (rendered.IsFailure)
                {
                    return Result.Failure<OperationFailure?>(rendered.Error);
                }

                message = rendered.Value.Trim();
            }

            return Result.Success<OperationFailure?>(Platform(rule.Code, message));
        }

        return status is >= 200 and < 300
            ? Result.Success<OperationFailure?>(null)
            : Result.Success<OperationFailure?>(Platform(DefaultCode(status), $"The platform answered {status}."));
    }

    public static string CodeName(CanonicalErrorCode code) => JsonNamingPolicy.CamelCase.ConvertName(code.ToString());

    private Result<bool> Holds(ErrorCondition condition, JsonNode? body)
    {
        var matched = paths.Items(condition.Path, body);
        if (matched.IsFailure)
        {
            return Result.Failure<bool>(matched.Error);
        }

        var present = matched.Value.Where(n => n is not null).ToList();
        var equal = present.Any(n => TextOf(n!) == condition.Value);
        return condition.Operator switch
        {
            ConditionOperator.Exists => present.Count > 0,
            ConditionOperator.Missing => present.Count == 0,
            ConditionOperator.EqualTo => equal,
            ConditionOperator.NotEqualTo => !equal,
            _ => false,
        };
    }

    private static string TextOf(JsonNode node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : node.ToJsonString();

    private static bool StatusMatches(string pattern, int status) => pattern switch
    {
        "*" => true,
        [var digit, 'x', 'x'] => status / 100 == digit - '0',
        _ => int.TryParse(pattern, out var exact) && exact == status,
    };

    private static CanonicalErrorCode DefaultCode(int status) => status switch
    {
        400 or 422 => CanonicalErrorCode.InvalidInput,
        401 or 403 => CanonicalErrorCode.Unauthorized,
        404 => CanonicalErrorCode.NotFound,
        409 => CanonicalErrorCode.Conflict,
        429 => CanonicalErrorCode.RateLimited,
        >= 500 => CanonicalErrorCode.Unavailable,
        _ => CanonicalErrorCode.Unknown,
    };

    private static OperationFailure Platform(CanonicalErrorCode code, string message) =>
        new(FailureStage.Platform, CodeName(code), message);
}
