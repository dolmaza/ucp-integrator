using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Models.Checkout;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Checkout;

namespace UcpIntegrator.Application.Checkout.Queries.GetCheckout;

/// <summary>
/// Re-reads the platform cart and answers from it (ADR-0003). Unlike other queries it goes through the
/// repository rather than a read model: the answer comes from the platform, and the status it implies is saved.
/// </summary>
internal sealed class GetCheckoutQueryHandler(CheckoutWorkflow workflow, ICheckoutSessionRepository sessions)
    : IQueryHandler<GetCheckoutQuery, UcpOutcome<CheckoutResponse>>
{
    public async Task<Result<UcpOutcome<CheckoutResponse>>> HandleAsync(GetCheckoutQuery query, CancellationToken cancellationToken)
    {
        var ucp = query.Ucp;
        var session = await sessions.GetAsync(new CheckoutSessionId(query.Id), cancellationToken);
        if (session is null || !session.BelongsTo(ucp.AgentProfileUrl))
        {
            return UcpOutcomes.Refuse<CheckoutResponse>(await workflow.RefusalAsync(ucp, CheckoutWorkflow.NotFound, cancellationToken));
        }

        session.ExpireIfDue(workflow.Now);
        var refreshed = await workflow.RefreshPaymentAsync(ucp.Ports, session, cancellationToken);
        if (refreshed.IsFailure)
        {
            return refreshed.Error;
        }

        if (session.IsTerminal || session.HasOrder)
        {
            var terminal = await workflow.RespondTerminalAsync(ucp, session, [], cancellationToken);
            return terminal.IsFailure ? terminal.Error : UcpOutcomes.Accept(terminal.Value);
        }

        var cart = await workflow.ReadCartAsync(ucp, session, cancellationToken);
        if (cart.IsFailure)
        {
            return cart.Error;
        }

        if (cart.Value is null)
        {
            session.Cancel(workflow.Now);
            var gone = await workflow.RespondTerminalAsync(
                ucp, session, [UcpMessage.Error(UcpErrorCodes.NotFound, "The store no longer holds this checkout's cart.", UcpSeverity.Unrecoverable)],
                cancellationToken);
            return gone.IsFailure ? gone.Error : UcpOutcomes.Accept(gone.Value);
        }

        var state = await workflow.StateAsync(ucp, session, cart.Value, cancellationToken);
        if (state.IsFailure)
        {
            return state.Error;
        }

        var response = await workflow.RespondAsync(ucp, state.Value, [], cancellationToken);
        return response.IsFailure ? response.Error : UcpOutcomes.Accept(response.Value);
    }
}
