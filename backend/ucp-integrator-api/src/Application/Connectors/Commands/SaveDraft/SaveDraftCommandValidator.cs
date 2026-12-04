using FluentValidation;
using UcpIntegrator.Domain.Connectors.Operations;

namespace UcpIntegrator.Application.Connectors.Commands.SaveDraft;

/// <summary>
/// Only what keeps a draft storable. Drafts are work in progress, so mapping problems are reported back
/// (and block testing), not rejected here.
/// </summary>
internal sealed class SaveDraftCommandValidator : AbstractValidator<SaveDraftCommand>
{
    public SaveDraftCommandValidator()
    {
        RuleFor(c => c.Definition).NotNull();
        RuleFor(c => c.Definition.BaseUrl).NotEmpty().MaximumLength(2048).When(c => c.Definition is not null);
        RuleFor(c => c.Definition.Operations.Count)
            .LessThanOrEqualTo(OperationCatalog.All.Count)
            .When(c => c.Definition?.Operations is not null)
            .WithMessage("The definition has more operations than the contract.");
    }
}
