using Microsoft.Extensions.Logging;
using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Store;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Mapping;
using UcpIntegrator.Application.Ucp.Models.Cart;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.Application.Ucp.Shopping;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Carts;

namespace UcpIntegrator.Application.Carts.Commands.CreateCart;

internal sealed class CreateCartCommandHandler(
    CartWorkflow workflow, ICartSessionRepository carts, StoreSettingsProvider settings, ILogger<CreateCartCommandHandler> logger)
    : ICommandHandler<CreateCartCommand, UcpOutcome<CartResponse>>
{
    public async Task<Result<UcpOutcome<CartResponse>>> HandleAsync(CreateCartCommand command, CancellationToken cancellationToken)
    {
        var (ucp, request) = (command.Ucp, command.Request);
        var lines = LineItemMapping.ToCanonical(request.LineItems, workflow.Options.MaxLineItems);
        if (lines.IsFailure)
        {
            return lines.Error;
        }

        if (lines.Value.Count == 0)
        {
            return UcpErrors.InvalidRequest("A cart needs at least one line item.");
        }

        var store = await settings.CurrentAsync(cancellationToken);
        var created = await ucp.Ports.Cart.CreateAsync(new CreateCartInput(store.Profile.Currency, request.Context?.Language), cancellationToken);
        if (created.IsFailure)
        {
            return PlatformFailures.Unavailable(logger, "cart.create", created.Error);
        }

        var lined = await ucp.Ports.Cart.SetLinesAsync(new SetCartLinesInput(created.Value.Ref, lines.Value), cancellationToken);
        if (lined.IsFailure)
        {
            return PlatformFailures.IsRefusal(lined.Error)
                ? UcpOutcomes.Refuse<CartResponse>(
                    await workflow.RefusalAsync(ucp, CartEditor.LineRefusal(lined.Error, UcpSeverity.Unrecoverable), cancellationToken))
                : PlatformFailures.Unavailable(logger, "cart.setLines", lined.Error);
        }

        var session = CartSession.Start(lined.Value.Ref, lined.Value.Currency, ucp.AgentProfileUrl, workflow.Now, workflow.Options.CartLifetime);
        carts.Add(session);

        List<UcpMessage> messages = [];
        var applied = await workflow.ApplyAsync(ucp, lined.Value, request, lines: null, messages, cancellationToken);
        if (applied.IsFailure)
        {
            return applied.Error;
        }

        var response = await workflow.RespondAsync(ucp, session, applied.Value.Cart, applied.Value.Codes, messages, cancellationToken);
        return response.IsFailure ? response.Error : UcpOutcomes.Accept(response.Value, created: true);
    }
}
