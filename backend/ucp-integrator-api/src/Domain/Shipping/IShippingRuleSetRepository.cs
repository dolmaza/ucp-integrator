namespace UcpIntegrator.Domain.Shipping;

/// <summary>Single-tenant: the deployment has at most one rule set.</summary>
public interface IShippingRuleSetRepository
{
    Task<ShippingRuleSet?> GetAsync(CancellationToken cancellationToken);

    void Add(ShippingRuleSet ruleSet);
}
