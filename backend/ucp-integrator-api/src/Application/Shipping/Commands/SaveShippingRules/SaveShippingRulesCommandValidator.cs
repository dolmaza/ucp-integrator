using FluentValidation;
using UcpIntegrator.Domain.Shipping;

namespace UcpIntegrator.Application.Shipping.Commands.SaveShippingRules;

internal sealed class SaveShippingRulesCommandValidator : AbstractValidator<SaveShippingRulesCommand>
{
    public SaveShippingRulesCommandValidator()
    {
        RuleFor(c => c.Revision).GreaterThanOrEqualTo(0);
        RuleFor(c => c.Currency).NotEmpty().Length(3);
        RuleFor(c => c.Rates).NotNull().Must(r => r.Count <= ShippingRuleSet.MaxRates);
        RuleForEach(c => c.Rates).ChildRules(rate =>
        {
            rate.RuleFor(r => r.Id).NotEmpty().MaximumLength(ShippingRate.MaxIdLength);
            rate.RuleFor(r => r.Title).NotEmpty().MaximumLength(ShippingRate.MaxTextLength);
            rate.RuleFor(r => r.Kind).IsInEnum();
            rate.RuleFor(r => r.PriceMinor).GreaterThanOrEqualTo(0);
            rate.RuleFor(r => r.FreeFromMinor).GreaterThanOrEqualTo(0);
            rate.RuleFor(r => r.Areas).NotNull().Must(a => a.Count <= ShippingRate.MaxAreas);
        });
    }
}
