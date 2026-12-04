using FluentValidation;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Behaviors;

internal sealed class ValidatingCommandHandler<TCommand, TResponse>(
    ICommandHandler<TCommand, TResponse> inner,
    IEnumerable<IValidator<TCommand>> validators) : ICommandHandler<TCommand, TResponse>
{
    public async Task<Result<TResponse>> HandleAsync(TCommand command, CancellationToken cancellationToken) =>
        await ValidationFailure.ValidateAsync(validators, command, cancellationToken) is { } error
            ? Result.Failure<TResponse>(error)
            : await inner.HandleAsync(command, cancellationToken);
}
