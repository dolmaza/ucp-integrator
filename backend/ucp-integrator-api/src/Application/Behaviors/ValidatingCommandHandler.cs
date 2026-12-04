using FluentValidation;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Behaviors;

internal sealed class ValidatingCommandHandler<TCommand>(
    ICommandHandler<TCommand> inner,
    IEnumerable<IValidator<TCommand>> validators) : ICommandHandler<TCommand>
{
    public async Task<Result> HandleAsync(TCommand command, CancellationToken cancellationToken) =>
        await ValidationFailure.ValidateAsync(validators, command, cancellationToken) is { } error
            ? Result.Failure(error)
            : await inner.HandleAsync(command, cancellationToken);
}
