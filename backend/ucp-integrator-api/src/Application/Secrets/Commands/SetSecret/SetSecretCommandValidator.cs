using FluentValidation;

namespace UcpIntegrator.Application.Secrets.Commands.SetSecret;

internal sealed class SetSecretCommandValidator : AbstractValidator<SetSecretCommand>
{
    public const int MaxValueLength = 8192;

    public SetSecretCommandValidator()
    {
        RuleFor(c => c.Name).MustBeSecretName();
        RuleFor(c => c.Value).NotEmpty().MaximumLength(MaxValueLength);
    }
}
