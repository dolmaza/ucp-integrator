using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors;

namespace UcpIntegrator.Application.Connectors.Commands.PublishVersion;

internal sealed class PublishVersionCommandHandler(IConnectorRepository connectors, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<PublishVersionCommand>
{
    public async Task<Result> HandleAsync(PublishVersionCommand command, CancellationToken cancellationToken)
    {
        if (await connectors.GetAsync(cancellationToken) is not { } connector)
        {
            return Result.Failure(ConnectorErrors.NotFound);
        }

        var published = connector.Publish(command.VersionNumber, clock.GetUtcNow());
        return published.IsFailure
            ? published
            : await unitOfWork.SaveChangesAsync(ConnectorErrors.StaleRevision, cancellationToken);
    }
}
