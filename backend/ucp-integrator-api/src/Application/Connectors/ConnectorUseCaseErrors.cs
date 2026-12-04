using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Connectors;

public static class ConnectorUseCaseErrors
{
    public static readonly Error TemplateNotFound =
        Error.Validation("Connector.TemplateNotFound", "There is no connector template with that key.");

    public static readonly Error DefinitionHasProblems =
        Error.Conflict("Connector.DefinitionHasProblems", "Fix the problems in the definition before testing it.");

    public static readonly Error OperationNotDefined =
        Error.Validation("Connector.OperationNotDefined", "This version does not define that operation.");
}
