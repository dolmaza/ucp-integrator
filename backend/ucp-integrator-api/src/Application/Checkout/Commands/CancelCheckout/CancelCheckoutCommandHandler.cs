using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Models.Checkout;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Checkout;

namespace UcpIntegrator.Application.Checkout.Commands.CancelCheckout;

/// <summary>Cancels a session; canceling one that is already canceled answers the same canceled checkout again.</summary>
internal sealed class CancelCheckoutCommandHandler(CheckoutWorkflow workflow, ICheckoutSessionRepository sessions)
    : ICommandHandler<CancelCheckoutCommand, UcpOutcome<CheckoutResponse>>
{
    public async Task<Result<UcpOutcome<CheckoutResponse>>> HandleAsync(CancelCheckoutCommand command, CancellationToken cancellationToken)
    {
        var session = await sessions.GetAsync(new CheckoutSessionId(command.Id), cancellationToken);
        if (session is null || !session.BelongsTo(command.Ucp.AgentProfileUrl))
        {
            return UcpOutcomes.Refuse<CheckoutResponse>(await workflow.RefusalAsync(command.Ucp, CheckoutWorkflow.NotFound, cancellationToken));
        }

        var canceled = session.Cancel(workflow.Now);
        var response = await workflow.RespondTerminalAsync(
            command.Ucp, session, canceled.IsFailure ? [CheckoutWorkflow.StateRefusal(canceled.Error)] : [], cancellationToken);
        return response.IsFailure ? response.Error : UcpOutcomes.Accept(response.Value);
    }
}
