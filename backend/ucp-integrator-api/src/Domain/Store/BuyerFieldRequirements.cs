namespace UcpIntegrator.Domain.Store;

/// <summary>
/// What a checkout must carry before it is ready to complete. Personal ID, district and landmark travel in the
/// vendor extensions <c>com.ucpintegration.shopping.buyer_identity</c> and <c>…address_details</c>.
/// </summary>
public sealed record BuyerFieldRequirements(
    ContactRequirement Contact = ContactRequirement.EmailOrPhone,
    bool FullName = false,
    bool PersonalId = false,
    bool District = false,
    bool Landmark = false)
{
    public static readonly BuyerFieldRequirements Default = new();
}
