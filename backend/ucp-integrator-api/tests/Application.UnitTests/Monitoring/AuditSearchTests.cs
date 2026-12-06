using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Monitoring;
using UcpIntegrator.Application.Monitoring.Dtos;
using UcpIntegrator.Application.Monitoring.Queries.SearchAuditLog;

namespace UcpIntegrator.Application.UnitTests.Monitoring;

public sealed class AuditSearchTests
{
    [Fact]
    public void Cursor_RoundTrips()
    {
        var at = new DateTimeOffset(2026, 12, 6, 10, 11, 12, TimeSpan.Zero).AddTicks(1230);
        var id = Guid.CreateVersion7();

        AuditCursor.Decode(AuditCursor.Encode(at, id)).Should().Be((at, id));
    }

    [Theory]
    [InlineData("not-a-cursor")]
    [InlineData("MTIzNDU")]
    [InlineData("")]
    public void Cursor_RejectsAnythingItDidNotIssue(string cursor)
    {
        AuditCursor.Decode(cursor).Should().BeNull();
    }

    [Fact]
    public async Task Search_PassesCleanFiltersAndClampsTheLimit()
    {
        var reads = new RecordingReads();
        var handler = new SearchAuditLogQueryHandler(reads);

        var result = await handler.HandleAsync(new SearchAuditLogQuery(Operation: " complete_checkout ", Outcome: "refused", Text: "  req-1 ", Limit: 5000), default);

        result.IsSuccess.Should().BeTrue();
        reads.Last!.Operation.Should().Be("complete_checkout");
        reads.Last.Text.Should().Be("req-1");
        reads.Last.Limit.Should().Be(SearchAuditLogQueryHandler.MaxLimit);
    }

    [Theory]
    [InlineData("nope", null)]
    [InlineData(null, "grpc")]
    public async Task Search_RefusesUnknownOutcomesAndTransports(string? outcome, string? transport)
    {
        var result = await new SearchAuditLogQueryHandler(new RecordingReads()).HandleAsync(new SearchAuditLogQuery(Outcome: outcome, Transport: transport), default);

        result.Error.Should().Be(MonitoringErrors.InvalidFilter);
    }

    [Fact]
    public async Task Search_RefusesAForgedCursor()
    {
        var result = await new SearchAuditLogQueryHandler(new RecordingReads()).HandleAsync(new SearchAuditLogQuery(Before: "forged"), default);

        result.Error.Should().Be(MonitoringErrors.InvalidCursor);
    }

    private sealed class RecordingReads : IAuditReadService
    {
        public AuditSearch? Last { get; private set; }

        public Task<AuditPageDto> SearchAsync(AuditSearch search, CancellationToken cancellationToken)
        {
            Last = search;
            return Task.FromResult(new AuditPageDto([], null));
        }

        public Task<AuditEntryDto?> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult<AuditEntryDto?>(null);
    }
}
