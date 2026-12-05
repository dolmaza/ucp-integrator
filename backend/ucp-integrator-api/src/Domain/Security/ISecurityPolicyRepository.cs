namespace UcpIntegrator.Domain.Security;

/// <summary>Single-tenant: the deployment has at most one policy record.</summary>
public interface ISecurityPolicyRepository
{
    Task<SecurityPolicy?> GetAsync(CancellationToken cancellationToken);

    void Add(SecurityPolicy policy);
}
