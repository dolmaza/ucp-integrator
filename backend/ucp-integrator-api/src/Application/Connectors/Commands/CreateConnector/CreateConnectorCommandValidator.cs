using FluentValidation;
using UcpIntegrator.Domain.Connectors;

namespace UcpIntegrator.Application.Connectors.Commands.CreateConnector;

internal sealed class CreateConnectorCommandValidator : AbstractValidator<CreateConnectorCommand>
{
    public CreateConnectorCommandValidator()
    {
        RuleFor(c => c.Name).NotEmpty().MaximumLength(Connector.MaxNameLength);
        RuleFor(c => c.TemplateKey).MaximumLength(100);
    }
}
