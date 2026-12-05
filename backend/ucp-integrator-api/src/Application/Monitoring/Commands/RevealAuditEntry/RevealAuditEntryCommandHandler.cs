using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Monitoring.Dtos;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Monitoring.Commands.RevealAuditEntry;

/// <summary>Opens an entry's sealed payloads for an Admin; the reveal is written down before anything is shown (ADR-0018).</summary>
internal sealed class RevealAuditEntryCommandHandler(IAuditReadService reads, IAuditRevealer revealer, ICurrentUser currentUser, TimeProvider clock)
    : ICommandHandler<RevealAuditEntryCommand, RevealedAuditPayloadDto>
{
    public async Task<Result<RevealedAuditPayloadDto>> HandleAsync(RevealAuditEntryCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } adminId)
        {
            return Error.Unauthorized("Audit.Anonymous", "Sign in to reveal an audit entry.");
        }

        var entry = await reads.GetAsync(command.Id, cancellationToken);
        if (entry is null)
        {
            return MonitoringErrors.EntryNotFound;
        }

        if (!entry.Revealable)
        {
            return MonitoringErrors.NotRevealable;
        }

        var revealed = await revealer.RevealAsync(command.Id, adminId, clock.GetUtcNow(), cancellationToken);
        return revealed is null ? MonitoringErrors.EntryNotFound : revealed;
    }
}
