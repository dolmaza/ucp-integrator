using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Application.Connectors.Canonical;
using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Application.Connectors.Diagnostics;

/// <summary>Every problem that stops a definition from running: structure, syntax and the canonical contract.</summary>
internal sealed class DefinitionDiagnostics(IDefinitionSyntaxChecker syntax)
{
    public IReadOnlyList<DefinitionProblem> Find(ConnectorDefinition definition)
    {
        var contract =
            from operation in definition.Operations
            let shape = OperationContracts.Find(operation.Key)
            where shape is not null && operation.Value.Response.Fields is not null
            from problem in MappingContractChecker.Check(operation.Value.Response, shape.OutputType, "operations", operation.Key, "response")
            select problem;

        return [.. definition.FindProblems(), .. syntax.Check(definition), .. contract];
    }
}
