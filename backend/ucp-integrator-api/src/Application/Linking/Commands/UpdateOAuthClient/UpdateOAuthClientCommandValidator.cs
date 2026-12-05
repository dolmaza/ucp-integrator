using FluentValidation;
using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Application.Linking.Commands.UpdateOAuthClient;

internal sealed class UpdateOAuthClientCommandValidator : AbstractValidator<UpdateOAuthClientCommand>
{
    public UpdateOAuthClientCommandValidator()
    {
        RuleFor(c => c.Revision).GreaterThan(0);
        RuleFor(c => c.Name).NotEmpty().MaximumLength(OAuthClient.MaxNameLength);
        RuleFor(c => c.RedirectUris).NotEmpty().Must(u => u is null || u.Count <= OAuthClient.MaxRedirectUris);
        RuleForEach(c => c.RedirectUris).NotEmpty().MaximumLength(OAuthClient.MaxRedirectUriLength);
    }
}
