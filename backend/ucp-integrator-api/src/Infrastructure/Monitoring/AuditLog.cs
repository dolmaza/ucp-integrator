using Microsoft.Extensions.Logging;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Monitoring;

namespace UcpIntegrator.Infrastructure.Monitoring;

/// <summary>
/// The audit log (ADR-0018): most entries are queued and written in the background; the ones that must not be lost
/// are written before the call's answer leaves.
/// </summary>
internal sealed partial class AuditLog(AuditLogQueue queue, AuditLogWriter writer, ILogger<AuditLog> logger) : IAuditLog
{
    private static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(5);

    public void Record(AuditRecord record) => queue.Record(record);

    public async Task RecordNowAsync(AuditRecord record, Guid? entryId, CancellationToken cancellationToken)
    {
        // Not the request's token: an agent that hangs up must not lose the entry.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(WriteTimeout);
        try
        {
            await writer.UpsertAsync(record, entryId, deadline.Token);
        }
        catch (Exception exception) when (exception is NpgsqlException or TimeoutException or InvalidOperationException or OperationCanceledException)
        {
            LogFailed(logger, record.Operation, record.ResourceId, entryId is not null, exception.Message);
            GatewayMetrics.RecordAuditDropped();
        }
    }

    [LoggerMessage(Level = LogLevel.Error,
        Message = "Could not write the audit entry of {Operation} on {ResourceId} (an entry saved with the session exists: {Tracked}): {Detail}")]
    private static partial void LogFailed(ILogger logger, string operation, string? resourceId, bool tracked, string detail);
}
