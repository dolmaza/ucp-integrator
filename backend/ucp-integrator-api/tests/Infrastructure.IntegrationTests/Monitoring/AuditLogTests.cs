using System.Text;
using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Monitoring;
using UcpIntegrator.Infrastructure.IntegrationTests.Security;
using UcpIntegrator.Infrastructure.Monitoring;
using UcpIntegrator.Infrastructure.Security.Pii;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Monitoring;

[Collection(PostgresTestGroup.Name)]
public sealed class AuditLogTests(PostgresDatabase database) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);

    private readonly PiiProtector _pii = TestPii.Create();

    public Task InitializeAsync() => database.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task WrittenEntries_AreMaskedForReading_AndRevealedOnlyWithARecord()
    {
        var writer = new AuditLogWriter(new AuditLogQueue(), database.DataSource, _pii, NullLogger<AuditLogWriter>.Instance);
        await writer.WriteAsync([Record("req-1", Now, """{"buyer":{"last_name":"Beridze","phone_number":"+995555123456"}}""")], default);

        var reads = new AuditReadService(database.DataSource);
        var page = await reads.SearchAsync(Search(text: "req-1"), default);
        var summary = page.Items.Should().ContainSingle().Subject;
        summary.Operation.Should().Be("create_checkout");
        summary.ResourceId.Should().Be("chk_1");

        var entry = (await reads.GetAsync(summary.Id, default))!;
        entry.RequestMasked.Should().NotContain("Beridze").And.Contain("•56");
        entry.Revealable.Should().BeTrue();
        entry.Reveals.Should().BeEmpty();

        await using (var connection = await database.DataSource.OpenConnectionAsync())
        {
            (await connection.ExecuteScalarAsync<string>("select request_sealed from audit_entries")).Should().NotContain("Beridze");
        }

        var adminId = Guid.NewGuid();
        var revealed = await new AuditRevealer(database.DataSource, _pii, NullLogger<AuditRevealer>.Instance).RevealAsync(summary.Id, adminId, Now, default);

        revealed!.Request.Should().Contain("Beridze").And.Contain("+995555123456");
        (await reads.GetAsync(summary.Id, default))!.Reveals.Should().ContainSingle().Which.RevealedAt.Should().Be(Now);
    }

    [Fact]
    public async Task Search_FiltersAndPagesNewestFirst()
    {
        var writer = new AuditLogWriter(new AuditLogQueue(), database.DataSource, _pii, NullLogger<AuditLogWriter>.Instance);
        await writer.WriteAsync(
        [
            .. Enumerable.Range(0, 5).Select(i => Record($"req-{i}", Now.AddMinutes(i), "{}")),
            Record("req-refused", Now.AddMinutes(10), "{}", outcome: AuditOutcomes.Refused, errorCode: "mandate_expired", transport: "mcp"),
        ], default);
        var reads = new AuditReadService(database.DataSource);

        var first = await reads.SearchAsync(Search(limit: 4), default);
        first.Items.Select(i => i.RequestId).Should().Equal("req-refused", "req-4", "req-3", "req-2");
        var second = await reads.SearchAsync(Search(limit: 4) with { Before = AuditCursor.Decode(first.NextCursor!) }, default);
        second.Items.Select(i => i.RequestId).Should().Equal("req-1", "req-0");
        second.NextCursor.Should().BeNull();

        (await reads.SearchAsync(Search() with { Outcome = AuditOutcomes.Refused, Transport = "mcp" }, default)).Items.Should().ContainSingle();
        (await reads.SearchAsync(Search(text: "mandate_expired"), default)).Items.Should().ContainSingle();
        (await reads.SearchAsync(Search() with { From = Now.AddMinutes(3) }, default)).Items.Should().HaveCount(3);
    }

    [Fact]
    public async Task APayloadOverTheLimit_IsCutShortAndNotSealed()
    {
        var writer = new AuditLogWriter(new AuditLogQueue(), database.DataSource, _pii, NullLogger<AuditLogWriter>.Instance);
        var big = $$"""{"note":"{{new string('x', AuditLogWriter.MaxPayloadBytes + 10)}}"}""";

        var row = writer.ToRow(Record("req-big", Now, big));

        row.Truncated.Should().BeTrue();
        row.RequestSealed.Should().BeNull();
        row.RequestMasked!.Length.Should().BeLessThanOrEqualTo(AuditLogWriter.MaxPayloadBytes + 1);
        row.ResponseSealed.Should().NotBeNull();
    }

    [Fact]
    public async Task ACompletionsEntry_IsSavedWithTheUnitOfWork_FollowsTheCheckout_AndTheFullRecordIsWrittenOverIt()
    {
        // Security review M10. The saves below stand for the handler's: the claim, then the outcome.
        await using var db = database.CreateDb();
        var audit = new CompletionAudit(db);
        var status = "complete_in_progress";
        audit.Describe("req-pay", "rest", "complete_checkout", "dev.ucp.shopping.checkout", Now);
        audit.EntryId.Should().BeNull("nothing is claimed yet");

        audit.Track("chk_9", "https://agent.example/profile", buyerLinked: true, () => status);
        await db.SaveChangesAsync();

        // Had the process stopped here, this is what the log would show: an attempt that never answered.
        (await EntriesAsync()).Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { Id = audit.EntryId!.Value, Outcome = AuditOutcomes.Failed, ErrorCode = CompletionAudit.Interrupted, ResourceStatus = "complete_in_progress", RequestMasked = (string?)null });

        status = "completed";
        await db.SaveChangesAsync();
        (await EntriesAsync()).Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { Outcome = AuditOutcomes.Success, ErrorCode = (string?)null, ResourceStatus = "completed", StatusCode = 200 });

        var writer = new AuditLogWriter(new AuditLogQueue(), database.DataSource, _pii, NullLogger<AuditLogWriter>.Instance);
        var record = new AuditRecord(Now, "req-pay", "rest", "complete_checkout", "dev.ucp.shopping.checkout", "https://agent.example/profile", true, 200,
            AuditOutcomes.Success, null, "chk_9", "completed", 420, """{"payment":{}}"""u8.ToArray(), """{"id":"chk_9","status":"completed"}"""u8.ToArray());
        await writer.UpsertAsync(record, audit.EntryId, default);

        var written = (await EntriesAsync()).Should().ContainSingle("the full record replaces the entry, it does not add one").Subject;
        written.DurationMs.Should().Be(420);
        written.RequestMasked.Should().NotBeNull();
        written.ResponseSealed.Should().NotBeNull();

        // With no entry to write over (a completion refused before it claimed anything), the record is simply written.
        await writer.UpsertAsync(record with { RequestId = "req-refused", Outcome = AuditOutcomes.Refused }, null, default);
        (await EntriesAsync()).Should().HaveCount(2);
    }

    private async Task<List<AuditEntryRow>> EntriesAsync()
    {
        await using var db = database.CreateDb();
        return await db.Set<AuditEntryRow>().AsNoTracking().OrderBy(e => e.RequestId).ToListAsync();
    }

    private static AuditSearch Search(string? text = null, int limit = 50) => new(null, null, null, null, null, null, text, null, limit);

    private static AuditRecord Record(
        string requestId, DateTimeOffset at, string request, string outcome = AuditOutcomes.Success, string? errorCode = null, string transport = "rest") =>
        new(at, requestId, transport, "create_checkout", "dev.ucp.shopping.checkout", "https://agent.example/profile", false, 201, outcome, errorCode,
            "chk_1", "incomplete", 42, Encoding.UTF8.GetBytes(request), """{"id":"chk_1","status":"incomplete"}"""u8.ToArray());
}
