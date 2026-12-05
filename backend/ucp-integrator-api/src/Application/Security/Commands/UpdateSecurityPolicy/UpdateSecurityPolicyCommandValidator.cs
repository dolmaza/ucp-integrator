using FluentValidation;
using UcpIntegrator.Domain.Security;

namespace UcpIntegrator.Application.Security.Commands.UpdateSecurityPolicy;

internal sealed class UpdateSecurityPolicyCommandValidator : AbstractValidator<UpdateSecurityPolicyCommand>
{
    public UpdateSecurityPolicyCommandValidator()
    {
        RuleFor(c => c.Revision).GreaterThanOrEqualTo(0);
        RuleFor(c => c.NewAgentStatus).IsInEnum();
        RuleFor(c => c.DefaultRateLimitPerMinute).InclusiveBetween(1, SecurityPolicy.MaxRateLimitPerMinute);
        RuleFor(c => c.DataRetentionDays).InclusiveBetween(SecurityPolicy.MinRetentionDays, SecurityPolicy.MaxRetentionDays);
    }
}
