namespace UcpIntegrator.Application.Abstractions.Agents;

/// <param name="RetryAfter">When refused, how long until a request would be admitted.</param>
public sealed record RateLimitDecision(bool Allowed, TimeSpan RetryAfter)
{
    public static RateLimitDecision Admit { get; } = new(true, TimeSpan.Zero);
}
