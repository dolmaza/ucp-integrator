using FluentValidation;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Application.Agents.Commands.IssueApiKey;

internal sealed class IssueApiKeyCommandValidator : AbstractValidator<IssueApiKeyCommand>
{
    public IssueApiKeyCommandValidator() => RuleFor(c => c.Label).MaximumLength(AgentApiKey.MaxLabelLength);
}
