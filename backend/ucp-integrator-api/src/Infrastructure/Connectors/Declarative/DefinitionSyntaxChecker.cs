using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Paths;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Templating;

namespace UcpIntegrator.Infrastructure.Connectors.Declarative;

internal sealed class DefinitionSyntaxChecker(ScribanSandbox templates, JsonPathQuery paths) : IDefinitionSyntaxChecker
{
    public IReadOnlyList<DefinitionProblem> Check(ConnectorDefinition definition)
    {
        List<DefinitionProblem> problems = [];
        void Template(string? source, params string[] at)
        {
            if (source is not null && templates.Parse(source) is { IsFailure: true } parsed)
            {
                problems.Add(new(DefinitionPointer.Of(at), parsed.Error.Message));
            }
        }

        void Path(string? source, params string[] at)
        {
            if (!string.IsNullOrWhiteSpace(source) && paths.Parse(source) is { IsFailure: true } parsed)
            {
                problems.Add(new(DefinitionPointer.Of(at), parsed.Error.Message));
            }
        }

        void Mapping(FieldMapping mapping, string[] at)
        {
            Path(mapping.Path, [.. at, "path"]);
            Template(mapping.Template, [.. at, "template"]);
            foreach (var (name, child) in mapping.Fields ?? new Dictionary<string, FieldMapping>())
            {
                Mapping(child, [.. at, "fields", name]);
            }

            if (mapping.Items is { } items)
            {
                Mapping(items, [.. at, "items"]);
            }
        }

        Template(definition.Auth.PayloadTemplate, "auth", "payloadTemplate");
        foreach (var (name, value) in definition.Headers)
        {
            Template(value, "headers", name);
        }

        foreach (var (key, operation) in definition.Operations)
        {
            Template(operation.Path, "operations", key, "path");
            Template(operation.Body, "operations", key, "body");
            foreach (var (name, value) in operation.Query)
            {
                Template(value, "operations", key, "query", name);
            }

            foreach (var (name, value) in operation.Headers)
            {
                Template(value, "operations", key, "headers", name);
            }

            Mapping(operation.Response, ["operations", key, "response"]);
            foreach (var (rule, index) in operation.Errors.Select((r, i) => (r, i.ToString(System.Globalization.CultureInfo.InvariantCulture))))
            {
                Path(rule.When?.Path, "operations", key, "errors", index, "when", "path");
                Template(rule.Message, "operations", key, "errors", index, "message");
            }
        }

        foreach (var (key, sample) in definition.SampleInputs)
        {
            Template(sample, "sampleInputs", key);
        }

        return problems;
    }
}
