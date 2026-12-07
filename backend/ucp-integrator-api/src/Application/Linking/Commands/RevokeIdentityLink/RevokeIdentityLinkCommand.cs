using UcpIntegrator.Application.Abstractions.Monitoring;

namespace UcpIntegrator.Application.Linking.Commands.RevokeIdentityLink;

public sealed record RevokeIdentityLinkCommand(Guid Id) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("identity_link.revoke", Id);
}
