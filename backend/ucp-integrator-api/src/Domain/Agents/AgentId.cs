namespace UcpIntegrator.Domain.Agents;

public readonly record struct AgentId(Guid Value)
{
    public static AgentId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
