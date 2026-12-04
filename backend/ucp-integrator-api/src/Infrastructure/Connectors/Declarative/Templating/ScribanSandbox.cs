using System.Collections.Concurrent;
using System.Globalization;
using Scriban;
using Scriban.Runtime;
using Scriban.Syntax;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Infrastructure.Connectors.Declarative.Templating;

/// <summary>
/// Runs connector templates written in the admin UI. They get data only (no .NET objects, so no reflection
/// surface), no includes or eval, and hard limits on loops, recursion, output size, regex time and wall time.
/// </summary>
internal sealed class ScribanSandbox
{
    public const string SyntaxErrorCode = "Template.Syntax";
    public const string RuntimeErrorCode = "Template.Runtime";

    private const int CachedTemplates = 4096;
    private static readonly TimeSpan RenderBudget = TimeSpan.FromMilliseconds(500);
    private static readonly string[] RemovedBuiltins = ["include", "include_join"];
    private static readonly string[] RemovedObjectFunctions = ["eval", "eval_template"];

    private readonly ConcurrentDictionary<string, Template> _parsed = new(StringComparer.Ordinal);

    public Result<Template> Parse(string source)
    {
        if (_parsed.TryGetValue(source, out var cached))
        {
            return cached;
        }

        var template = Template.Parse(source);
        if (template.HasErrors)
        {
            return Error.Validation(SyntaxErrorCode, string.Join(" ", template.Messages.Select(m => m.ToString())));
        }

        if (_parsed.Count < CachedTemplates)
        {
            _parsed.TryAdd(source, template);
        }

        return template;
    }

    public Result<string> Render(string source, ScriptObject globals, CancellationToken cancellationToken)
    {
        var template = Parse(source);
        if (template.IsFailure)
        {
            return template.Error;
        }

        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(RenderBudget);
        var context = CreateContext(budget.Token);
        context.PushGlobal(globals);

        try
        {
            return template.Value.Render(context);
        }
        catch (ScriptRuntimeException exception)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Error.Validation(RuntimeErrorCode, budget.IsCancellationRequested
                ? $"The template took longer than {RenderBudget.TotalMilliseconds:0} ms."
                : exception.OriginalMessage);
        }
    }

    private static TemplateContext CreateContext(CancellationToken cancellationToken)
    {
        var context = new TemplateContext
        {
            CancellationToken = cancellationToken,
            TemplateLoader = null,
            StrictVariables = false,
            EnableRelaxedTargetAccess = true,
            EnableNullIndexer = true,
            LoopLimit = 1000,
            RecursiveLimit = 32,
            ObjectRecursionLimit = 32,
            LimitToString = 100_000,
            OutputLimit = 1_000_000,
            RegexTimeOut = TimeSpan.FromMilliseconds(100),
        };
        context.PushCulture(CultureInfo.InvariantCulture);

        foreach (var name in RemovedBuiltins)
        {
            context.BuiltinObject.Remove(name);
        }

        if (context.BuiltinObject["object"] is ScriptObject objectFunctions)
        {
            foreach (var name in RemovedObjectFunctions)
            {
                objectFunctions.Remove(name);
            }
        }

        return context;
    }
}
