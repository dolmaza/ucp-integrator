namespace UcpIntegrator.Application.Abstractions.Security;

/// <summary>The policy in force: the saved one, or the defaults before an admin saved any. Briefly cached.</summary>
public interface ISecurityPolicySource
{
    Task<SecurityPolicySnapshot> GetAsync(CancellationToken cancellationToken);

    /// <summary>Drops the cached policy after an admin change, so it applies on this instance at once.</summary>
    void Invalidate();
}
