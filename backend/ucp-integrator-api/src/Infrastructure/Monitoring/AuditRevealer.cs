using Dapper;
using Microsoft.Extensions.Logging;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Monitoring.Dtos;
using UcpIntegrator.Infrastructure.Security.Pii;

namespace UcpIntegrator.Infrastructure.Monitoring;

/// <summary>
/// Opens an entry's sealed payloads (ADR-0018). The reveal row is written in the same transaction that reads the
/// sealed values, and committed before they are opened: if it cannot be recorded, nothing is shown.
/// </summary>
internal sealed partial class AuditRevealer(NpgsqlDataSource dataSource, PiiProtector pii, ILogger<AuditRevealer> logger) : IAuditRevealer
{
    public async Task<RevealedAuditPayloadDto?> RevealAsync(Guid entryId, Guid adminId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var sealedRow = await connection.QuerySingleOrDefaultAsync<SealedRow>(new CommandDefinition(
            "select request_sealed, response_sealed from audit_entries where id = @entryId",
            new { entryId },
            transaction,
            cancellationToken: cancellationToken));
        if (sealedRow is null)
        {
            return null;
        }

        await connection.ExecuteAsync(new CommandDefinition(
            "insert into audit_reveals (id, entry_id, admin_id, revealed_at) values (@id, @entryId, @adminId, @at)",
            new { id = Guid.CreateVersion7(at), entryId, adminId, at },
            transaction,
            cancellationToken: cancellationToken));
        await transaction.CommitAsync(cancellationToken);

        LogRevealed(logger, entryId, adminId);
        return new RevealedAuditPayloadDto(
            entryId, Open(sealedRow.RequestSealed, AuditLogWriter.RequestPurpose), Open(sealedRow.ResponseSealed, AuditLogWriter.ResponsePurpose), at);
    }

    private string? Open(string? sealedText, string purpose) => sealedText is null ? null : pii.Open(sealedText, purpose);

    [LoggerMessage(Level = LogLevel.Information, Message = "Audit entry {EntryId} revealed by admin {AdminId}")]
    private static partial void LogRevealed(ILogger logger, Guid entryId, Guid adminId);

    private sealed class SealedRow
    {
        public string? RequestSealed { get; init; }

        public string? ResponseSealed { get; init; }
    }
}
