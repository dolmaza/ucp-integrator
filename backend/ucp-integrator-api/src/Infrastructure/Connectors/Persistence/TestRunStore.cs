using System.Text.Json;
using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Application.Connectors.Testing;
using UcpIntegrator.Infrastructure.Persistence;

namespace UcpIntegrator.Infrastructure.Connectors.Persistence;

internal sealed class TestRunStore(UcpIntegratorDbContext db) : ITestRunStore
{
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
            Results = JsonSerializer.Serialize(run.Results, ConnectorJson.Options),
        });
        await db.SaveChangesAsync(cancellationToken);
    }
}
