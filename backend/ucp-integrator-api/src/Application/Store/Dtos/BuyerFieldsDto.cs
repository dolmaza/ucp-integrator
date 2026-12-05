using UcpIntegrator.Domain.Store;

namespace UcpIntegrator.Application.Store.Dtos;

public sealed record BuyerFieldsDto(ContactRequirement Contact, bool FullName, bool PersonalId, bool District, bool Landmark)
{
    public static BuyerFieldsDto From(BuyerFieldRequirements fields) =>
        new(fields.Contact, fields.FullName, fields.PersonalId, fields.District, fields.Landmark);

    public BuyerFieldRequirements ToDomain() => new(Contact, FullName, PersonalId, District, Landmark);
}
