using UcpIntegrator.Application.Abstractions.Monitoring;

namespace UcpIntegrator.Application.Connectors.Commands.PublishVersion;

public sealed record PublishVersionCommand(int VersionNumber) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("connector.publish", VersionNumber);
}
