namespace UcpIntegrator.Domain.Store;

/// <summary>Which ways of reaching the buyer a checkout must carry before it can be completed.</summary>
public enum ContactRequirement
{
    EmailOrPhone,
    Email,
    Phone,
    EmailAndPhone,
}
