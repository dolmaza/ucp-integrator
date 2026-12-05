using FluentValidation;
using UcpIntegrator.Domain.Store;

namespace UcpIntegrator.Application.Store.Commands.UpdateStoreSettings;

internal sealed class UpdateStoreSettingsCommandValidator : AbstractValidator<UpdateStoreSettingsCommand>
{
    public UpdateStoreSettingsCommandValidator()
    {
        RuleFor(c => c.Revision).GreaterThanOrEqualTo(0);
        RuleFor(c => c.Name).NotEmpty().MaximumLength(StoreProfile.MaxNameLength);
        RuleFor(c => c.Currency).NotEmpty().Length(3);
        RuleFor(c => c.StorefrontUrl).MaximumLength(StoreProfile.MaxUrlLength);
        RuleFor(c => c.TermsUrl).MaximumLength(StoreProfile.MaxUrlLength);
        RuleFor(c => c.PrivacyUrl).MaximumLength(StoreProfile.MaxUrlLength);
        RuleFor(c => c.BuyerFields).NotNull();
        RuleFor(c => c.BuyerFields.Contact).IsInEnum().When(c => c.BuyerFields is not null);
    }
}
