using FluentValidation;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Application.Agents.Commands.RegisterAgent;

internal sealed class RegisterAgentCommandValidator : AbstractValidator<RegisterAgentCommand>
{
    public RegisterAgentCommandValidator()
    {
        RuleFor(c => c.ProfileUrl).NotEmpty().MaximumLength(Agent.MaxProfileUrlLength);
        RuleFor(c => c.Name).MaximumLength(Agent.MaxNameLength);
    }
}
