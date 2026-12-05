using UcpIntegrator.Infrastructure.IntegrationTests.Support;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Application.Connectors.Testing;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Domain.Connectors.Operations;
using UcpIntegrator.Infrastructure.Connectors.Persistence;
using UcpIntegrator.Infrastructure.Connectors.Templates;
using UcpIntegrator.Infrastructure.Persistence;
using UcpIntegrator.Infrastructure.IntegrationTests.Security;
using UcpIntegrator.Infrastructure.ReadServices;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Connectors.Persistence;

[Collection(PostgresTestGroup.Name)]
public sealed class ConnectorPersistenceTests(PostgresDatabase database) : IAsyncLifetime
{
    private static readonly Error Conflict = Error.Conflict("Test.Conflict", "conflict");
    private static readonly Infrastructure.Security.Pii.PiiProtector Pii = TestPii.Create();
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    private static readonly ConnectorDefinition Complete =
        new EmbeddedConnectorTemplates(Options.Create(new ConnectorTemplateOptions())).Find("mock-shop")!.Definition;

    public Task InitializeAsync() => database.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Connector_RoundTripsWithItsVersionsAndDefinitions()
    {
        await SaveNewConnectorAsync();

        await using var db = database.CreateDb();
        var loaded = await new ConnectorRepository(db).GetAsync(CancellationToken.None);

        loaded!.Name.Should().Be("Shop");
        var version = loaded.Versions.Should().ContainSingle().Subject;
        version.Status.Should().Be(ConnectorVersionStatus.Draft);
        SameJson(version.Definition, Complete).Should().BeTrue();
    }

    [Fact]
    public async Task Lifecycle_PublishThenNewDraft_IsSaved()
    {
        await SaveNewConnectorAsync();

        await ChangeAsync(c => c.MarkTested(1, 1, Now));
        await ChangeAsync(c => c.Publish(1, Now));
        await ChangeAsync(c => c.StartDraft(fromVersion: null, Now));

        var row = await new ConnectorReadService(database.DataSource, Pii).GetConnectorAsync(CancellationToken.None);
        row!.ActiveVersionNumber.Should().Be(1);
        row.Versions.Select(v => (v.Number, v.Status, v.IsActive, v.BasedOn)).Should().Equal(
            (2, ConnectorVersionStatus.Draft, false, (int?)1),
            (1, ConnectorVersionStatus.Published, true, (int?)null));
        SameJson(row.ActiveDefinition!, Complete).Should().BeTrue();
    }

    [Fact]
    public async Task ConcurrentEdits_TheSecondSaveConflicts()
    {
        await SaveNewConnectorAsync();
        await using var first = database.CreateDb();
        await using var second = database.CreateDb();
        var a = (await new ConnectorRepository(first).GetAsync(CancellationToken.None))!;
        var b = (await new ConnectorRepository(second).GetAsync(CancellationToken.None))!;

        a.UpdateDraft(1, Complete with { TimeoutSeconds = 20 }, Now).IsSuccess.Should().BeTrue();
        b.UpdateDraft(1, Complete with { TimeoutSeconds = 30 }, Now).IsSuccess.Should().BeTrue();

        (await new UnitOfWork(first, NoDomainEvents.Dispatcher).SaveChangesAsync(Conflict, CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await new UnitOfWork(second, NoDomainEvents.Dispatcher).SaveChangesAsync(Conflict, CancellationToken.None)).Error.Should().Be(Conflict);
    }

    [Fact]
    public async Task TestRuns_AreListedNewestFirstAndFilterableByOperation()
    {
        var versionId = await SaveNewConnectorAsync();
        await using (var db = database.CreateDb())
        {
            var store = new TestRunStore(db, Pii);
            await store.AddAsync(Run(versionId, Now, OperationKeys.CatalogSearch, OperationKeys.CartCreate), CancellationToken.None);
            await store.AddAsync(Run(versionId, Now.AddMinutes(1), OperationKeys.CartCreate), CancellationToken.None);
        }

        var reads = new ConnectorReadService(database.DataSource, Pii);
        var all = await reads.ListTestRunsAsync(1, operationKey: null, limit: 10, CancellationToken.None);
        var search = await reads.ListTestRunsAsync(1, OperationKeys.CatalogSearch, limit: 10, CancellationToken.None);

        all.Select(r => r.StartedAt).Should().Equal(Now.AddMinutes(1), Now);
        all[1].Results[0].Output!["items"]!.AsArray().Should().BeEmpty();
        all[1].Results[0].Exchange!.Response!.Status.Should().Be(200);
        search.Should().ContainSingle().Which.StartedAt.Should().Be(Now);
    }

    [Fact]
    public async Task DiscardingADraft_RemovesItsTestRuns()
    {
        var versionId = await SaveNewConnectorAsync();
        await ChangeAsync(c => c.MarkTested(1, 1, Now));
        await ChangeAsync(c => c.Publish(1, Now));
        await ChangeAsync(c => c.StartDraft(null, Now));
        var draftId = await VersionIdAsync(2);
        await using (var db = database.CreateDb())
        {
            await new TestRunStore(db, Pii).AddAsync(Run(draftId, Now, OperationKeys.CartCreate), CancellationToken.None);
            await new TestRunStore(db, Pii).AddAsync(Run(versionId, Now, OperationKeys.CartCreate), CancellationToken.None);
        }

        await ChangeAsync(c => c.DiscardDraft(2));

        var reads = new ConnectorReadService(database.DataSource, Pii);
        (await reads.ListTestRunsAsync(2, null, 10, CancellationToken.None)).Should().BeEmpty();
        (await reads.ListTestRunsAsync(1, null, 10, CancellationToken.None)).Should().ContainSingle();
    }

    private static TestRun Run(Guid versionId, DateTimeOffset startedAt, params string[] operations) => new(
        Guid.CreateVersion7(),
        versionId,
        1,
        1,
        operations.Length > 1 ? TestRunKind.Full : TestRunKind.Operation,
        Passed: true,
        startedAt,
        startedAt.AddSeconds(1),
        [
            .. operations.Select(key => new OperationTestResult(
                key,
                Passed: true,
                new JsonObject { ["query"] = "x" },
                new JsonObject { ["items"] = new JsonArray() },
                Failure: null,
                new HttpExchange(new HttpRequestRecord("GET", "https://shop.example/x", new Dictionary<string, string>(), null), new HttpResponseRecord(200, new Dictionary<string, string>(), "{}", false)),
                DurationMs: 12)),
        ]);

    /// <summary>jsonb keeps the content but not the key order, so compare as JSON trees.</summary>
    private static bool SameJson(ConnectorDefinition left, ConnectorDefinition right) => JsonNode.DeepEquals(
        JsonSerializer.SerializeToNode(left, ConnectorJson.Options), JsonSerializer.SerializeToNode(right, ConnectorJson.Options));

    private async Task<Guid> SaveNewConnectorAsync()
    {
        await using var db = database.CreateDb();
        var connector = Connector.Create("Shop", Complete, Now).Value;
        new ConnectorRepository(db).Add(connector);
        (await new UnitOfWork(db, NoDomainEvents.Dispatcher).SaveChangesAsync(Conflict, CancellationToken.None)).IsSuccess.Should().BeTrue();
        return connector.Find(1)!.Id;
    }

    private async Task<Guid> VersionIdAsync(int number)
    {
        await using var db = database.CreateDb();
        return (await new ConnectorRepository(db).GetAsync(CancellationToken.None))!.Find(number)!.Id;
    }

    private async Task ChangeAsync(Func<Connector, Result> change)
    {
        await using var db = database.CreateDb();
        var connector = (await new ConnectorRepository(db).GetAsync(CancellationToken.None))!;
        change(connector).IsSuccess.Should().BeTrue();
        (await new UnitOfWork(db, NoDomainEvents.Dispatcher).SaveChangesAsync(Conflict, CancellationToken.None)).IsSuccess.Should().BeTrue();
    }

}
