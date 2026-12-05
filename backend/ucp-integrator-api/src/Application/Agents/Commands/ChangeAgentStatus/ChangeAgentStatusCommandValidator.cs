using FluentValidation;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Application.Agents.Commands.ChangeAgentStatus;

internal sealed class ChangeAgentStatusCommandValidator : AbstractValidator<ChangeAgentStatusCommand>
{
    public ChangeAgentStatusCommandValidator() =>
        RuleFor(c => c.Status).Must(s => s is AgentStatus.Allowed or AgentStatus.Denied).WithMessage("Choose allowed or denied.");
}
