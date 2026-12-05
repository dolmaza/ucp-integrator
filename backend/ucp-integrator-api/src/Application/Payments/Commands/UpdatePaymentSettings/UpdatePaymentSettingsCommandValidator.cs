using FluentValidation;
using UcpIntegrator.Domain.Payments;

namespace UcpIntegrator.Application.Payments.Commands.UpdatePaymentSettings;

internal sealed class UpdatePaymentSettingsCommandValidator : AbstractValidator<UpdatePaymentSettingsCommand>
{
    public UpdatePaymentSettingsCommandValidator()
    {
        RuleFor(c => c.Revision).GreaterThanOrEqualTo(0);
        RuleFor(c => c.SavedCard).NotNull();
        RuleFor(c => c.SavedCard.MaxPerOrderMinor).GreaterThanOrEqualTo(0).When(c => c.SavedCard is not null);
        RuleFor(c => c.SavedCard.MaxPerDayMinor).GreaterThanOrEqualTo(0).When(c => c.SavedCard is not null);
        RuleFor(c => c.SavedCard.Categories).Must(c => c is null || c.Count <= PaymentSettings.MaxCategories).When(c => c.SavedCard is not null)
            .WithMessage($"List at most {PaymentSettings.MaxCategories} categories.");
        When(c => c.Wallet is not null, () =>
        {
            RuleFor(c => c.Wallet!.Name).NotEmpty().MaximumLength(128);
            RuleFor(c => c.Wallet!.Version).NotEmpty().MaximumLength(10);
            RuleFor(c => c.Wallet!.SpecUrl).NotEmpty().MaximumLength(WalletHandler.MaxUrlLength);
            RuleFor(c => c.Wallet!.SchemaUrl).NotEmpty().MaximumLength(WalletHandler.MaxUrlLength);
            RuleFor(c => c.Wallet!.ConfigJson).MaximumLength(WalletHandler.MaxConfigLength);
        });
    }
}
