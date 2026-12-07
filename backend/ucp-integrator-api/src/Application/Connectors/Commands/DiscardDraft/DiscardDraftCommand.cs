using UcpIntegrator.Application.Abstractions.Monitoring;

namespace UcpIntegrator.Application.Connectors.Commands.DiscardDraft;

public sealed record DiscardDraftCommand(int VersionNumber) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("connector.draft.discard", VersionNumber);
}
