using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Mapping;
using UcpIntegrator.Application.Ucp.Models.Checkout;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Checkout;

namespace UcpIntegrator.Application.Checkout.Commands.UpdateCheckout;

/// <summary>Update Checkout is a full replacement of what the agent writes (checkout/rest.md, Update Checkout).</summary>
internal sealed class UpdateCheckoutCommandHandler(CheckoutWorkflow workflow, ICheckoutSessionRepository sessions)
    : ICommandHandler<UpdateCheckoutCommand, UcpOutcome<CheckoutResponse>>
{
    public async Task<Result<UcpOutcome<CheckoutResponse>>> HandleAsync(UpdateCheckoutCommand command, CancellationToken cancellationToken)
    {
        var ucp = command.Ucp;
        var session = await sessions.GetAsync(new CheckoutSessionId(command.Id), cancellationToken);
        if (session is null || !session.BelongsTo(ucp.AgentProfileUrl))
        {
            return UcpOutcomes.Refuse<CheckoutResponse>(await workflow.RefusalAsync(ucp, CheckoutWorkflow.NotFound, cancellationToken));
        }

        session.ExpireIfDue(workflow.Now);
        var updatable = session.EnsureUpdatable();
        if (updatable.IsFailure)
        {
            var terminal = await workflow.RespondTerminalAsync(ucp, session, [CheckoutWorkflow.StateRefusal(updatable.Error)], cancellationToken);
            return terminal.IsFailure ? terminal.Error : UcpOutcomes.Accept(terminal.Value);
        }

        var lines = LineItemMapping.ToCanonical(command.Request.LineItems, workflow.Options.MaxLineItems);
        if (lines.IsFailure)
        {
            return lines.Error;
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

        List<UcpMessage> messages = [];
        var applied = await workflow.ApplyAsync(ucp, session, cart.Value, command.Request, lines.Value, messages, cancellationToken);
        if (applied.IsFailure)
        {
            return applied.Error;
        }

        var response = await workflow.RespondAsync(ucp, applied.Value, messages, cancellationToken);
        return response.IsFailure ? response.Error : UcpOutcomes.Accept(response.Value);
    }
}
