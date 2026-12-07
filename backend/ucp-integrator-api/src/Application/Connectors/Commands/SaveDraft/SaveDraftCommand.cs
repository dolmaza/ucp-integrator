using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Application.Connectors.Commands.SaveDraft;

/// <param name="ExpectedDefinitionRevision">The revision the editor loaded; a newer one on the server means someone else saved first.</param>
public sealed record SaveDraftCommand(int VersionNumber, int ExpectedDefinitionRevision, ConnectorDefinition Definition) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("connector.draft.save", VersionNumber, ("baseUrl", Definition.BaseUrl));
}
