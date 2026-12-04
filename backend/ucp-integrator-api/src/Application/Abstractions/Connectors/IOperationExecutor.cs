using System.Text.Json.Nodes;
using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Application.Abstractions.Connectors;

/// <summary>Runs one declarative operation against the platform: render the request, call, map the response.</summary>
public interface IOperationExecutor
{
    /// <param name="input">The canonical operation input, as templates see it under <c>input</c>.</param>
    Task<OperationExecution> ExecuteAsync(
        ConnectorDefinition definition, string operationKey, JsonObject input, CancellationToken cancellationToken);
}
