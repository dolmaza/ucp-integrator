using FluentValidation;

namespace UcpIntegrator.Application.Linking.Commands.UpdateIdentityLinkingSettings;

internal sealed class UpdateIdentityLinkingSettingsCommandValidator : AbstractValidator<UpdateIdentityLinkingSettingsCommand>
{
    public UpdateIdentityLinkingSettingsCommandValidator()
    {
        RuleFor(c => c.Revision).GreaterThanOrEqualTo(0);
        RuleFor(c => c.SmsSender).MaximumLength(15);
        RuleFor(c => c.EmailSender).MaximumLength(254);
        RuleFor(c => c.Otp).NotNull();
        RuleFor(c => c.Tokens).NotNull();
    }
}
