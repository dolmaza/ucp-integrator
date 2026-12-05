using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Orders;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Application.Orders.Messages;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Orders.Commands.IngestPlatformWebhook;

/// <summary>
/// Accepts the platform's word that orders changed and leaves the reading to the Worker, so the platform gets its
/// answer at once and a slow store never holds its own webhook open.
/// </summary>
internal sealed class IngestPlatformWebhookCommandHandler(IPlatformWebhookVerifier verifier, IOutbox outbox, IUnitOfWork unitOfWork)
    : ICommandHandler<IngestPlatformWebhookCommand>
{
    public async Task<Result> HandleAsync(IngestPlatformWebhookCommand command, CancellationToken cancellationToken)
    {
        var verified = await verifier.VerifyAsync(command.Body, command.Headers, cancellationToken);
        if (verified.IsFailure)
        {
            return Result.Failure(verified.Error);
        }

        foreach (var orderRef in verified.Value.Distinct(StringComparer.Ordinal))
        {
            outbox.Enqueue(new PlatformOrderSignalMessage(orderRef));
        }

        return await unitOfWork.SaveChangesAsync(PlatformWebhookErrors.Unreadable, cancellationToken);
    }
}
