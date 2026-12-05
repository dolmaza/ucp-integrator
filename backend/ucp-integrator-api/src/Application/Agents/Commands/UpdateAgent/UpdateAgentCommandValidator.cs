using FluentValidation;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Application.Agents.Commands.UpdateAgent;

internal sealed class UpdateAgentCommandValidator : AbstractValidator<UpdateAgentCommand>
{
    public UpdateAgentCommandValidator()
    {
        RuleFor(c => c.Revision).GreaterThan(0);
        RuleFor(c => c.Name).MaximumLength(Agent.MaxNameLength);
        RuleFor(c => c.RateLimitPerMinute).InclusiveBetween(1, Agent.MaxRateLimitPerMinute).When(c => c.RateLimitPerMinute is not null);
    }
}
