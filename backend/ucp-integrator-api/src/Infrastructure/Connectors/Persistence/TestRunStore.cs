using System.Text.Json;
using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Application.Connectors.Testing;
using UcpIntegrator.Infrastructure.Persistence;
using UcpIntegrator.Infrastructure.Security.Pii;

namespace UcpIntegrator.Infrastructure.Connectors.Persistence;

/// <summary>Stores runs with their results sealed: they hold platform payloads that may carry customer data.</summary>
internal sealed class TestRunStore(UcpIntegratorDbContext db, PiiProtector pii) : ITestRunStore
{
    public const string ResultsPurpose = "connector_test_runs.results";

    public async Task AddAsync(TestRun run, CancellationToken cancellationToken)
    {
        db.TestRuns.Add(new StoredTestRun
        {
            Id = run.Id,
            VersionId = run.VersionId,
            VersionNumber = run.VersionNumber,
            DefinitionRevision = run.DefinitionRevision,
            Kind = JsonNamingPolicy.CamelCase.ConvertName(run.Kind.ToString()),
            Passed = run.Passed,
            StartedAt = run.StartedAt,
            FinishedAt = run.FinishedAt,
            OperationKeys = [.. run.Results.Select(r => r.OperationKey)],
            Results = pii.Seal(JsonSerializer.Serialize(run.Results, ConnectorJson.Options), ResultsPurpose),
        });
        await db.SaveChangesAsync(cancellationToken);
    }
}
