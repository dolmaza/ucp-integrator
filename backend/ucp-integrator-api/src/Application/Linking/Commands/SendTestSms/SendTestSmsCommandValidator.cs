using FluentValidation;

namespace UcpIntegrator.Application.Linking.Commands.SendTestSms;

internal sealed class SendTestSmsCommandValidator : AbstractValidator<SendTestSmsCommand>
{
    public SendTestSmsCommandValidator()
    {
        RuleFor(c => c.Phone).NotEmpty().MaximumLength(32);
        RuleFor(c => c.Locale).MaximumLength(5);
    }
}
