using UcpIntegrator.Application.Abstractions.Agents;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Application.Agents;

/// <summary>Whether a UCP request may go on, and as whom.</summary>
public sealed record AgentAdmission
{
    private AgentAdmission(AgentId? agent, AgentAuthMethod method, Error? error, TimeSpan? retryAfter)
    {
        Agent = agent;
        Method = method;
        Error = error;
        RetryAfter = retryAfter;
    }

    public AgentId? Agent { get; }

    public AgentAuthMethod Method { get; }

    public Error? Error { get; }

    /// <summary>Set when the agent is over its rate limit.</summary>
    public TimeSpan? RetryAfter { get; }

    public bool Admitted => Error is null;

    public static AgentAdmission Admit(AgentId agent, AgentAuthMethod method) => new(agent, method, null, null);

    public static AgentAdmission Refuse(Error error) => new(null, AgentAuthMethod.None, error, null);

    public static AgentAdmission Throttle(TimeSpan retryAfter) => new(
        null,
        AgentAuthMethod.None,
        Error.Failure(Ucp.UcpErrorCodes.RateLimited, "This agent is over its request rate limit. Retry after the Retry-After interval."),
        retryAfter);
}
