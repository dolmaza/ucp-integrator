using UcpIntegrator.Application.Abstractions.Monitoring;

namespace UcpIntegrator.Application.Connectors.Commands.RunTest;

/// <param name="OperationKey">One operation to try while editing; without it, a full run of every defined operation.</param>
public sealed record RunTestCommand(int VersionNumber, string? OperationKey) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("connector.test", VersionNumber, ("operation", OperationKey));
}
