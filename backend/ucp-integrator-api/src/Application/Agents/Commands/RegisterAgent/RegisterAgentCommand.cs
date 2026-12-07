using UcpIntegrator.Application.Abstractions.Monitoring;

namespace UcpIntegrator.Application.Agents.Commands.RegisterAgent;

/// <summary>Adds a partner platform before it calls, already allowed.</summary>
public sealed record RegisterAgentCommand(string ProfileUrl, string? Name) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of("agent.register", ProfileUrl, ("name", Name));
}
