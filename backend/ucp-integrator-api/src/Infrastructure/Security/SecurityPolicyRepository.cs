using Microsoft.EntityFrameworkCore;
using UcpIntegrator.Domain.Security;
using UcpIntegrator.Infrastructure.Persistence;

namespace UcpIntegrator.Infrastructure.Security;

internal sealed class SecurityPolicyRepository(UcpIntegratorDbContext db) : ISecurityPolicyRepository
{
    public Task<SecurityPolicy?> GetAsync(CancellationToken cancellationToken) =>
        db.SecurityPolicies.OrderBy(p => p.Id).FirstOrDefaultAsync(cancellationToken);

    public void Add(SecurityPolicy policy) => db.SecurityPolicies.Add(policy);
}
