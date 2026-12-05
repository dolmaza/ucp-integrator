using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Application.Abstractions.Connectors;

/// <summary>Parses every Scriban template and JSONPath in a definition and reports the ones that don't parse.</summary>
public interface IDefinitionSyntaxChecker
{
    IReadOnlyList<DefinitionProblem> Check(ConnectorDefinition definition);
}
