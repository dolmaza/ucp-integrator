using FluentValidation;
using UcpIntegrator.Application.Abstractions.Security;

namespace UcpIntegrator.Application.Secrets.Commands.SetSecret;

internal sealed class SetSecretCommandValidator : AbstractValidator<SetSecretCommand>
{
    public const int MaxValueLength = 8192;

    public SetSecretCommandValidator()
    {
        RuleFor(c => c.Name).MustBeSecretName();
        RuleFor(c => c.Value).NotEmpty().MaximumLength(MaxValueLength).When(c => c.Value is not null);
        RuleFor(c => c).Must(c => c.Value is not null || c.AllowedHosts is not null)
            .WithName(nameof(SetSecretCommand.Value))
            .WithMessage("Send a value, the allowed hosts, or both.");
        RuleFor(c => c.AllowedHosts!)
            .Must(hosts => hosts.Count <= SecretHosts.MaxHosts)
            .WithMessage($"A secret may be bound to at most {SecretHosts.MaxHosts} hosts.")
            .When(c => c.AllowedHosts is not null);
        RuleForEach(c => c.AllowedHosts)
            .Must(host => SecretHosts.Normalize(host) is not null)
            .WithMessage("An allowed host is a host name, optionally with a port (shop.example or shop.example:8443): no scheme, path or wildcard.");
    }
}
