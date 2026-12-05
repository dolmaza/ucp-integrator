using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Models.Cart;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Carts;

namespace UcpIntegrator.Application.Carts.Commands.CancelCart;

/// <summary>Answers the cart as it was before canceling (cart/index.md, Cancel Cart); afterwards it is not found.</summary>
internal sealed class CancelCartCommandHandler(CartWorkflow workflow, ICartSessionRepository carts)
    : ICommandHandler<CancelCartCommand, UcpOutcome<CartResponse>>
{
    public async Task<Result<UcpOutcome<CartResponse>>> HandleAsync(CancelCartCommand command, CancellationToken cancellationToken)
    {
        var ucp = command.Ucp;
        var session = await carts.GetAsync(new CartSessionId(command.Id), cancellationToken);
        if (!CartWorkflow.IsUsable(session, ucp, workflow.Now))
        {
            return UcpOutcomes.Refuse<CartResponse>(await workflow.RefusalAsync(ucp, CartWorkflow.NotFound, cancellationToken));
        }

        var cart = await workflow.ReadAsync(ucp, session!, cancellationToken);
        if (cart.IsFailure)
        {
            return cart.Error;
        }

        var canceled = session!.Cancel(workflow.Now);
        if (canceled.IsFailure)
        {
            return canceled.Error;
        }

        if (cart.Value is null)
        {
            var saved = await workflow.RespondAsync(ucp, session, EmptyCart(session), null, [], cancellationToken);
            return saved.IsFailure ? saved.Error : UcpOutcomes.Accept(saved.Value);
        }

        var response = await workflow.RespondAsync(ucp, session, cart.Value, null, [], cancellationToken);
        return response.IsFailure ? response.Error : UcpOutcomes.Accept(response.Value);
    }

    private static Abstractions.Commerce.Models.CanonicalCart EmptyCart(CartSession session) => new(
        session.PlatformCartRef, session.Currency, [], new(0, session.Currency), new(0, session.Currency));
}
