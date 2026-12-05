using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Models.Cart;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Carts;

namespace UcpIntegrator.Application.Carts.Queries.GetCart;

/// <summary>Reads through to the platform cart (ADR-0003).</summary>
internal sealed class GetCartQueryHandler(CartWorkflow workflow, ICartSessionRepository carts) : IQueryHandler<GetCartQuery, UcpOutcome<CartResponse>>
{
    public async Task<Result<UcpOutcome<CartResponse>>> HandleAsync(GetCartQuery query, CancellationToken cancellationToken)
    {
        var ucp = query.Ucp;
        var session = await carts.GetAsync(new CartSessionId(query.Id), cancellationToken);
        if (!CartWorkflow.IsUsable(session, ucp, workflow.Now))
        {
            return UcpOutcomes.Refuse<CartResponse>(await workflow.RefusalAsync(ucp, CartWorkflow.NotFound, cancellationToken));
        }

        var cart = await workflow.ReadAsync(ucp, session!, cancellationToken);
        if (cart.IsFailure)
        {
            return cart.Error;
        }

        if (cart.Value is null)
        {
            return UcpOutcomes.Refuse<CartResponse>(await workflow.RefusalAsync(ucp, CartWorkflow.NotFound, cancellationToken));
        }

        var response = await workflow.RespondAsync(ucp, session!, cart.Value, null, [], cancellationToken);
        return response.IsFailure ? response.Error : UcpOutcomes.Accept(response.Value);
    }
}
