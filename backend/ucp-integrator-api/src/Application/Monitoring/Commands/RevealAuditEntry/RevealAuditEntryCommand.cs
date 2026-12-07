using UcpIntegrator.Application.Abstractions.Monitoring;

namespace UcpIntegrator.Application.Monitoring.Commands.RevealAuditEntry;

public sealed record RevealAuditEntryCommand(Guid Id) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("audit.reveal", Id);
}
