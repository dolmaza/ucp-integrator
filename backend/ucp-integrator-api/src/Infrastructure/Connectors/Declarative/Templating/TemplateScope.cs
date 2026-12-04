using System.Collections.Immutable;
using Scriban.Runtime;

namespace UcpIntegrator.Infrastructure.Connectors.Declarative.Templating;

/// <summary>The variables a template sees; values are converted to script values once and shared.</summary>
internal sealed class TemplateScope
{
    private readonly ImmutableDictionary<string, object?> _values;

    private TemplateScope(ImmutableDictionary<string, object?> values) => _values = values;

    public static TemplateScope Empty { get; } = new(ImmutableDictionary.Create<string, object?>(StringComparer.Ordinal));

    public TemplateScope With(string name, object? value) => new(_values.SetItem(name, value));

    public ScriptObject ToGlobals()
    {
        var globals = new ScriptObject();
        foreach (var (name, value) in _values)
        {
            globals.SetValue(name, value, readOnly: true);
        }

        return globals;
    }
}
