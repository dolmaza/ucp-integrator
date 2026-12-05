namespace UcpIntegrator.Domain.Agents;

/// <summary>Whether an agent platform may shop here (ADR-0007, agent registry).</summary>
public enum AgentStatus
{
    /// <summary>Seen and authenticated, waiting for an admin to decide. Its requests are refused.</summary>
    PendingApproval,

    Allowed,

    Denied,
}
