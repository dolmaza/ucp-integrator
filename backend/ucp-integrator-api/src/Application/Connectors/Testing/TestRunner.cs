using System.Diagnostics;
using System.Text.Json.Nodes;
using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Application.Connectors.Canonical;
using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Application.Connectors.Testing;

/// <summary>
/// Runs operations against the live platform with their sample inputs, each able to use what the earlier ones
/// returned, and checks every output against the canonical contract.
/// </summary>
internal sealed class TestRunner(IOperationExecutor executor, ISampleInputRenderer renderer)
{
    public async Task<IReadOnlyList<OperationTestResult>> RunAsync(
        ConnectorDefinition definition,
        IEnumerable<string> operationKeys,
        IReadOnlyDictionary<string, JsonNode> earlierResults,
        CancellationToken cancellationToken)
    {
        var results = new Dictionary<string, JsonNode>(earlierResults, StringComparer.Ordinal);
        List<OperationTestResult> outcomes = [];

        foreach (var contract in operationKeys.Select(OperationContracts.Get))
        {
            var outcome = await RunOneAsync(definition, contract, results, cancellationToken);
            if (outcome is { Passed: true, Output: { } output })
            {
                results[contract.ResultName] = output.DeepClone();
            }

            outcomes.Add(outcome);
        }

        return outcomes;
    }

    private async Task<OperationTestResult> RunOneAsync(
        ConnectorDefinition definition,
        OperationContract contract,
        IReadOnlyDictionary<string, JsonNode> results,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var template = definition.SampleInputs.GetValueOrDefault(contract.Key) ?? contract.DefaultSampleInput;

        var rendered = renderer.Render(template, results, cancellationToken);
        if (rendered.IsFailure)
        {
            return Failed(null, new OperationFailure(FailureStage.Input, rendered.Error.Code, rendered.Error.Message));
        }

        var input = rendered.Value;
        var inputCheck = CanonicalJson.Bind(input, contract.InputType);
        if (inputCheck.IsFailure)
        {
            return Failed(input, new OperationFailure(FailureStage.Input, inputCheck.Error.Code, inputCheck.Error.Message));
        }

        var execution = await executor.ExecuteAsync(definition, contract.Key, input, cancellationToken);
        if (!execution.Succeeded)
        {
            return new(contract.Key, false, input, null, execution.Failure, execution.Exchange, (long)execution.Duration.TotalMilliseconds);
        }

        var outputCheck = CanonicalJson.Bind(execution.Output, contract.OutputType);
        var failure = outputCheck.IsFailure
            ? new OperationFailure(FailureStage.Contract, outputCheck.Error.Code, outputCheck.Error.Message)
            : null;

        return new(contract.Key, failure is null, input, execution.Output, failure, execution.Exchange, (long)execution.Duration.TotalMilliseconds);

        OperationTestResult Failed(JsonNode? sentInput, OperationFailure reason) =>
            new(contract.Key, false, sentInput, null, reason, null, stopwatch.ElapsedMilliseconds);
    }
}
