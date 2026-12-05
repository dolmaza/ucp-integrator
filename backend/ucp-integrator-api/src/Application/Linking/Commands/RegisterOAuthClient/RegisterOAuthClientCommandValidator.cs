using FluentValidation;
using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Application.Linking.Commands.RegisterOAuthClient;

internal sealed class RegisterOAuthClientCommandValidator : AbstractValidator<RegisterOAuthClientCommand>
{
    public RegisterOAuthClientCommandValidator()
    {
        RuleFor(c => c.AgentId).NotEmpty();
        RuleFor(c => c.Name).NotEmpty().MaximumLength(OAuthClient.MaxNameLength);
        RuleFor(c => c.RedirectUris).NotEmpty().Must(u => u is null || u.Count <= OAuthClient.MaxRedirectUris);
        RuleForEach(c => c.RedirectUris).NotEmpty().MaximumLength(OAuthClient.MaxRedirectUriLength);
    }
}
