using Microsoft.EntityFrameworkCore;
using UcpIntegrator.Domain.Shipping;
using UcpIntegrator.Infrastructure.Persistence;

namespace UcpIntegrator.Infrastructure.Shopping;

internal sealed class ShippingRuleSetRepository(UcpIntegratorDbContext db) : IShippingRuleSetRepository
{
    public Task<ShippingRuleSet?> GetAsync(CancellationToken cancellationToken) =>
        db.ShippingRuleSets.OrderBy(r => r.Id).FirstOrDefaultAsync(cancellationToken);

    public void Add(ShippingRuleSet ruleSet) => db.ShippingRuleSets.Add(ruleSet);
}
