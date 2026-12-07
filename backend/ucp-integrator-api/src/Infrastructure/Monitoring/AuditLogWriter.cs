using Dapper;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Monitoring;
using UcpIntegrator.Infrastructure.Security.Pii;

namespace UcpIntegrator.Infrastructure.Monitoring;

/// <summary>
/// Drains <see cref="AuditLogQueue"/> into <c>audit_entries</c> in batches (ADR-0018): each payload masked for reading
/// and sealed for an audited reveal. A batch that cannot be written is logged and dropped; the gateway goes on.
/// </summary>
internal sealed partial class AuditLogWriter(AuditLogQueue queue, NpgsqlDataSource dataSource, PiiProtector pii, ILogger<AuditLogWriter> logger)
    : BackgroundService
{
    public const string RequestPurpose = "audit-request";
    public const string ResponsePurpose = "audit-response";

    /// <summary>The most of a payload kept, masked and sealed; beyond it the masked copy is cut short and nothing is sealed.</summary>
    public const int MaxPayloadBytes = 64 * 1024;

    private const int BatchSize = 200;
    private static readonly TimeSpan DrainOnStop = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var batch = new List<AuditRecord>(BatchSize);
        try
        {
            while (await queue.Reader.WaitToReadAsync(stoppingToken))
            {
                await DrainAsync(batch, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Write what is already queued before the host goes.
            using var drain = new CancellationTokenSource(DrainOnStop);
            try
            {
                await DrainAsync(batch, drain.Token);
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    private async Task DrainAsync(List<AuditRecord> batch, CancellationToken cancellationToken)
    {
        while (true)
        {
            batch.Clear();
            while (batch.Count < BatchSize && queue.Reader.TryRead(out var record))
            {
                batch.Add(record);
            }

            if (batch.Count == 0)
            {
                return;
            }

            try
            {
                await WriteAsync(batch, cancellationToken);
            }
            catch (Exception exception) when (exception is NpgsqlException or TimeoutException or InvalidOperationException)
            {
                LogFailed(logger, batch.Count, exception.Message);
                for (var i = 0; i < batch.Count; i++)
                {
                    GatewayMetrics.RecordAuditDropped();
                }
            }
        }
    }

    internal async Task WriteAsync(IReadOnlyList<AuditRecord> records, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var import = await connection.BeginBinaryImportAsync(
            """
            copy audit_entries (id, occurred_at, request_id, transport, operation, capability, agent_profile_url, buyer_linked,
                status_code, outcome, error_code, resource_id, resource_status, duration_ms, request_masked, response_masked,
                request_sealed, response_sealed, truncated) from stdin (format binary)
            """,
            cancellationToken);
        foreach (var record in records)
        {
            var row = ToRow(record);
            await import.StartRowAsync(cancellationToken);
            await import.WriteAsync(row.Id, NpgsqlDbType.Uuid, cancellationToken);
            await import.WriteAsync(row.OccurredAt.UtcDateTime, NpgsqlDbType.TimestampTz, cancellationToken);
            await import.WriteAsync(row.RequestId, NpgsqlDbType.Varchar, cancellationToken);
            await import.WriteAsync(row.Transport, NpgsqlDbType.Varchar, cancellationToken);
            await import.WriteAsync(row.Operation, NpgsqlDbType.Varchar, cancellationToken);
            await import.WriteAsync(row.Capability, NpgsqlDbType.Varchar, cancellationToken);
            await WriteNullableAsync(import, row.AgentProfileUrl, NpgsqlDbType.Varchar, cancellationToken);
            await import.WriteAsync(row.BuyerLinked, NpgsqlDbType.Boolean, cancellationToken);
            await import.WriteAsync(row.StatusCode, NpgsqlDbType.Integer, cancellationToken);
            await import.WriteAsync(row.Outcome, NpgsqlDbType.Varchar, cancellationToken);
            await WriteNullableAsync(import, row.ErrorCode, NpgsqlDbType.Varchar, cancellationToken);
            await WriteNullableAsync(import, row.ResourceId, NpgsqlDbType.Varchar, cancellationToken);
            await WriteNullableAsync(import, row.ResourceStatus, NpgsqlDbType.Varchar, cancellationToken);
            await import.WriteAsync(row.DurationMs, NpgsqlDbType.Integer, cancellationToken);
            await WriteNullableAsync(import, row.RequestMasked, NpgsqlDbType.Text, cancellationToken);
            await WriteNullableAsync(import, row.ResponseMasked, NpgsqlDbType.Text, cancellationToken);
            await WriteNullableAsync(import, row.RequestSealed, NpgsqlDbType.Text, cancellationToken);
            await WriteNullableAsync(import, row.ResponseSealed, NpgsqlDbType.Text, cancellationToken);
            await import.WriteAsync(row.Truncated, NpgsqlDbType.Boolean, cancellationToken);
        }

        await import.CompleteAsync(cancellationToken);
    }

    /// <summary>
    /// Writes one entry now. With <paramref name="entryId"/>, over the entry the session's transaction saved under
    /// that id (or as a new one, had that save not happened).
    /// </summary>
    internal async Task UpsertAsync(AuditRecord record, Guid? entryId, CancellationToken cancellationToken)
    {
        var row = ToRow(record, entryId);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            insert into audit_entries (id, occurred_at, request_id, transport, operation, capability, agent_profile_url, buyer_linked,
                status_code, outcome, error_code, resource_id, resource_status, duration_ms, request_masked, response_masked,
                request_sealed, response_sealed, truncated)
            values (@Id, @OccurredAt, @RequestId, @Transport, @Operation, @Capability, @AgentProfileUrl, @BuyerLinked,
                @StatusCode, @Outcome, @ErrorCode, @ResourceId, @ResourceStatus, @DurationMs, @RequestMasked, @ResponseMasked,
                @RequestSealed, @ResponseSealed, @Truncated)
            on conflict (id) do update set
                agent_profile_url = excluded.agent_profile_url, buyer_linked = excluded.buyer_linked,
                status_code = excluded.status_code, outcome = excluded.outcome, error_code = excluded.error_code,
                resource_id = excluded.resource_id, resource_status = excluded.resource_status, duration_ms = excluded.duration_ms,
                request_masked = excluded.request_masked, response_masked = excluded.response_masked,
                request_sealed = excluded.request_sealed, response_sealed = excluded.response_sealed, truncated = excluded.truncated
            """,
            new
            {
                row.Id, OccurredAt = row.OccurredAt.ToUniversalTime(), row.RequestId, row.Transport, row.Operation, row.Capability,
                row.AgentProfileUrl, row.BuyerLinked, row.StatusCode, row.Outcome, row.ErrorCode, row.ResourceId, row.ResourceStatus,
                row.DurationMs, row.RequestMasked, row.ResponseMasked, row.RequestSealed, row.ResponseSealed, row.Truncated,
            },
            cancellationToken: cancellationToken));
    }

    internal AuditEntryRow ToRow(AuditRecord record, Guid? id = null)
    {
        var (requestMasked, requestSealed, requestCut) = Keep(record.Request.Span, RequestPurpose);
        var (responseMasked, responseSealed, responseCut) = Keep(record.Response.Span, ResponsePurpose);
        return new AuditEntryRow
        {
            Id = id ?? Guid.CreateVersion7(record.OccurredAt),
            OccurredAt = record.OccurredAt,
            RequestId = Cap(record.RequestId, 200) ?? string.Empty,
            Transport = record.Transport,
            Operation = record.Operation,
            Capability = record.Capability,
            AgentProfileUrl = Cap(record.AgentProfileUrl, 2048),
            BuyerLinked = record.BuyerLinked,
            StatusCode = record.StatusCode,
            Outcome = record.Outcome,
            ErrorCode = Cap(record.ErrorCode, 128),
            ResourceId = Cap(record.ResourceId, 128),
            ResourceStatus = Cap(record.ResourceStatus, 128),
            DurationMs = record.DurationMs,
            RequestMasked = requestMasked,
            ResponseMasked = responseMasked,
            RequestSealed = requestSealed,
            ResponseSealed = responseSealed,
            Truncated = requestCut || responseCut,
        };
    }

    private (string? Masked, string? Sealed, bool Truncated) Keep(ReadOnlySpan<byte> payload, string purpose)
    {
        if (payload.IsEmpty)
        {
            return (null, null, false);
        }

        var masked = PayloadMasker.Mask(payload);
        if (payload.Length > MaxPayloadBytes)
        {
            return (masked is { Length: > MaxPayloadBytes } ? masked[..MaxPayloadBytes] + "…" : masked, null, true);
        }

        return (masked, pii.Seal(System.Text.Encoding.UTF8.GetString(payload), purpose), false);
    }

    private static string? Cap(string? value, int length) => value is not null && value.Length > length ? value[..length] : value;

    private static Task WriteNullableAsync(NpgsqlBinaryImporter import, string? value, NpgsqlDbType type, CancellationToken cancellationToken) =>
        value is null ? import.WriteNullAsync(cancellationToken) : import.WriteAsync(value, type, cancellationToken);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not write {Count} audit entries; they are dropped: {Detail}")]
    private static partial void LogFailed(ILogger logger, int count, string detail);
}
