using System.Text.Json.Nodes;
using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors;
using UcpIntegrator.Application.Connectors.Canonical;
using UcpIntegrator.Application.Connectors.Diagnostics;
using UcpIntegrator.Application.Connectors.Dtos;
using UcpIntegrator.Application.Connectors.Testing;
using UcpIntegrator.Domain.Connectors.Operations;

namespace UcpIntegrator.Application.Connectors.Commands.RunTest;

/// <summary>
/// Tests a version against the live platform and keeps the record. A full run that passes marks a draft Tested,
/// but only if the draft is still the revision that ran: the run is long and the editor may have moved on.
/// </summary>
internal sealed class RunTestCommandHandler(
    IConnectorRepository connectors,
    IConnectorReadService reads,
    DefinitionDiagnostics diagnostics,
    TestRunner runner,
    ITestRunStore testRuns,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<RunTestCommand, TestRunResultDto>
{
    private const int RunsSearchedForEarlierResults = 50;

    public async Task<Result<TestRunResultDto>> HandleAsync(RunTestCommand command, CancellationToken cancellationToken)
    {
        if (await connectors.GetAsync(cancellationToken) is not { } connector)
        {
            return ConnectorErrors.NotFound;
        }

        if (connector.Find(command.VersionNumber) is not { } version)
        {
            return ConnectorErrors.VersionNotFound;
        }

        var definition = version.Definition;
        if (diagnostics.Find(definition).Count > 0)
        {
            return ConnectorUseCaseErrors.DefinitionHasProblems;
        }

        if (command.OperationKey is { } single && !definition.Operations.ContainsKey(single))
        {
            return ConnectorUseCaseErrors.OperationNotDefined;
        }

        var kind = command.OperationKey is null ? TestRunKind.Full : TestRunKind.Operation;
        IEnumerable<string> keys = command.OperationKey is { } key
            ? [key]
            : OperationCatalog.All.Select(o => o.Key).Where(definition.Operations.ContainsKey);
        var earlier = kind == TestRunKind.Operation
            ? await EarlierResultsAsync(version.Number, version.BasedOn, definition.BaseUrl, cancellationToken)
            : new Dictionary<string, JsonNode>();

        var startedAt = clock.GetUtcNow();
        var results = await runner.RunAsync(definition, keys, earlier, cancellationToken);
        var run = new TestRun(
            Guid.CreateVersion7(),
            version.Id,
            version.Number,
            version.DefinitionRevision,
            kind,
            Passed: results.Count > 0 && results.All(r => r.Passed),
            startedAt,
            clock.GetUtcNow(),
            results);

        await testRuns.AddAsync(run, cancellationToken);

        var status = version.Status;
        if (run is { Kind: TestRunKind.Full, Passed: true } && version.IsOpenDraft
            && connector.MarkTested(version.Number, run.DefinitionRevision, clock.GetUtcNow()).IsSuccess)
        {
            var saved = await unitOfWork.SaveChangesAsync(ConnectorErrors.DefinitionChangedDuringTest, cancellationToken);
            status = saved.IsSuccess ? version.Status : status;
        }

        return new TestRunResultDto(run, status);
    }

    /// <summary>
    /// The latest passing output of each operation, for a single operation's sample input to build on: from this
    /// version's runs, else from the version it was copied from, so a fresh draft can test one operation at once.
    /// Only outputs recorded against the platform the definition targets now are reused: after the base URL moves to
    /// another shop, an old cart or order ref could name a real record there, and a mutating test would change it.
    /// </summary>
    private async Task<Dictionary<string, JsonNode>> EarlierResultsAsync(
        int versionNumber, int? basedOn, string baseUrl, CancellationToken cancellationToken)
    {
        var results = new Dictionary<string, JsonNode>(StringComparer.Ordinal);
        foreach (var number in basedOn is { } source ? [versionNumber, source] : new[] { versionNumber })
        {
            var runs = await reads.ListTestRunsAsync(number, operationKey: null, RunsSearchedForEarlierResults, cancellationToken);
            foreach (var result in runs.SelectMany(r => r.Results)
                         .Where(r => r is { Passed: true, Output: not null } && IsUnder(r.Exchange?.Request.Url, baseUrl)))
            {
                results.TryAdd(OperationContract.ResultNameOf(result.OperationKey), result.Output!);
            }
        }

        return results;
    }

    /// <summary>The recorded request went to the same scheme, host and port, under the base URL's path.</summary>
    internal static bool IsUnder(string? recordedUrl, string baseUrl)
    {
        if (!Uri.TryCreate(recordedUrl, UriKind.Absolute, out var url) || !Uri.TryCreate(baseUrl, UriKind.Absolute, out var root))
        {
            return false;
        }

        var rootPath = root.AbsolutePath.TrimEnd('/');
        return string.Equals(url.Scheme, root.Scheme, StringComparison.OrdinalIgnoreCase)
            && string.Equals(url.IdnHost, root.IdnHost, StringComparison.OrdinalIgnoreCase)
            && url.Port == root.Port
            && (rootPath.Length == 0
                || url.AbsolutePath.Equals(rootPath, StringComparison.Ordinal)
                || url.AbsolutePath.StartsWith(rootPath + "/", StringComparison.Ordinal));
    }
}
