using Microsoft.Extensions.Logging;
using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Models.Checkout;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.Application.Ucp.Shopping;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Checkout;

namespace UcpIntegrator.Application.Checkout.Commands.CancelCheckout;

/// <summary>
/// Cancels a session; canceling one that is already canceled answers the same canceled checkout again. A pending order
/// the session placed is canceled on the platform first, so its stock is released.
/// </summary>
internal sealed class CancelCheckoutCommandHandler(
    CheckoutWorkflow workflow, ICheckoutSessionRepository sessions, ILogger<CancelCheckoutCommandHandler> logger)
    : ICommandHandler<CancelCheckoutCommand, UcpOutcome<CheckoutResponse>>
{
    public async Task<Result<UcpOutcome<CheckoutResponse>>> HandleAsync(CancelCheckoutCommand command, CancellationToken cancellationToken)
    {
        var session = await sessions.GetAsync(new CheckoutSessionId(command.Id), cancellationToken);
        if (session is null || !session.BelongsTo(command.Ucp.AgentProfileUrl))
        {
            return UcpOutcomes.Refuse<CheckoutResponse>(await workflow.RefusalAsync(command.Ucp, CheckoutWorkflow.NotFound, cancellationToken));
        }

        var refreshed = await workflow.RefreshPaymentAsync(command.Ucp.Ports, session, cancellationToken);
        if (refreshed.IsFailure)
        {
            return refreshed.Error;
        }

        if (session.HasOrder && !session.IsTerminal && session.Status != CheckoutStatus.CompleteInProgress)
        {
            var order = await command.Ucp.Ports.Order.CancelAsync(new OrderRefInput(session.PlatformOrderRef!), cancellationToken);
            if (order.IsFailure && !PlatformFailures.IsRefusal(order.Error))
            {
                return PlatformFailures.Unavailable(logger, "order.cancel", order.Error);
            }

            if (order.IsFailure)
            {
                // The platform kept the order, most often because it was paid since the refresh above. Read it again
                // and answer what it is now; a checkout whose order stands is never marked canceled.
                var reread = await workflow.RefreshPaymentAsync(command.Ucp.Ports, session, cancellationToken);
                if (reread.IsFailure)
                {
                    return reread.Error;
                }

                await workflow.SaveAsync(cancellationToken);
                if (!session.IsTerminal)
                {
                    var kept = await workflow.RespondTerminalAsync(command.Ucp, session, [OrderKept], cancellationToken);
                    return kept.IsFailure ? kept.Error : UcpOutcomes.Accept(kept.Value);
                }
            }
        }

        var canceled = session.Cancel(workflow.Now);
        var response = await workflow.RespondTerminalAsync(
            command.Ucp, session, canceled.IsFailure ? [CheckoutWorkflow.StateRefusal(canceled.Error)] : [], cancellationToken);
        return response.IsFailure ? response.Error : UcpOutcomes.Accept(response.Value);
    }

    private static readonly UcpMessage OrderKept = UcpMessage.Error(
        UcpErrorCodes.InvalidState,
        "The store would not cancel this order; it may already be paid or on its way. The checkout stays as it is.",
        UcpSeverity.Unrecoverable,
        "$.status");
}
