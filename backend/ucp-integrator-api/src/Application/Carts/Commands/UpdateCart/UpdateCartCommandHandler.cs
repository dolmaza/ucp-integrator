using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Mapping;
using UcpIntegrator.Application.Ucp.Models.Cart;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Carts;

namespace UcpIntegrator.Application.Carts.Commands.UpdateCart;

/// <summary>Update Cart is a full replacement of the cart's agent-writable fields; each update extends its expiry.</summary>
internal sealed class UpdateCartCommandHandler(CartWorkflow workflow, ICartSessionRepository carts)
    : ICommandHandler<UpdateCartCommand, UcpOutcome<CartResponse>>
{
    public async Task<Result<UcpOutcome<CartResponse>>> HandleAsync(UpdateCartCommand command, CancellationToken cancellationToken)
    {
        var ucp = command.Ucp;
        var session = await carts.GetAsync(new CartSessionId(command.Id), cancellationToken);
        if (!CartWorkflow.IsUsable(session, ucp, workflow.Now))
        {
            return UcpOutcomes.Refuse<CartResponse>(await workflow.RefusalAsync(ucp, CartWorkflow.NotFound, cancellationToken));
        }

        var lines = LineItemMapping.ToCanonical(command.Request.LineItems, workflow.Options.MaxLineItems);
        if (lines.IsFailure)
        {
            return lines.Error;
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

        List<UcpMessage> messages = [];
        var applied = await workflow.ApplyAsync(ucp, cart.Value, command.Request, lines.Value, messages, cancellationToken);
        if (applied.IsFailure)
        {
            return applied.Error;
        }

        var used = session!.Use(workflow.Now, workflow.Options.CartLifetime);
        if (used.IsFailure)
        {
            return used.Error;
        }

        var response = await workflow.RespondAsync(ucp, session, applied.Value.Cart, applied.Value.Codes, messages, cancellationToken);
        return response.IsFailure ? response.Error : UcpOutcomes.Accept(response.Value);
    }
}
