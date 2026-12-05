namespace UcpIntegrator.Application.Abstractions.Agents;

/// <summary>How a request proved which agent sent it.</summary>
public enum AgentAuthMethod
{
    /// <summary>Neither signed nor keyed; admitted only while the security policy allows unsigned requests.</summary>
    None,

    Signature,

    ApiKey,
}
