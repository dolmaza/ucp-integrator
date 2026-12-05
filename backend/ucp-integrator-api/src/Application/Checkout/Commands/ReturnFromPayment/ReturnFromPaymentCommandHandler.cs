using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Store;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Checkout;

namespace UcpIntegrator.Application.Checkout.Commands.ReturnFromPayment;

/// <summary>
/// The payment page's return (PLAN §3.3, payment callback): asks the platform whether the order is paid, records the
/// outcome, and says where to send the buyer: the order's page, or the storefront. Nothing about the session is
/// revealed to whoever opens the link; it only triggers a check the agent's next read would make anyway.
/// </summary>
internal sealed class ReturnFromPaymentCommandHandler(
    CheckoutWorkflow workflow, ICheckoutSessionRepository sessions, IActiveConnector connector, StoreSettingsProvider store)
    : ICommandHandler<ReturnFromPaymentCommand, string?>
{
    public async Task<Result<string?>> HandleAsync(ReturnFromPaymentCommand command, CancellationToken cancellationToken)
    {
        var storefront = (await store.CurrentAsync(cancellationToken)).Profile.StorefrontUrl;
        if (!command.Id.StartsWith(CheckoutSessionId.Prefix, StringComparison.Ordinal) || command.Id.Length > 64
            || await sessions.GetAsync(new CheckoutSessionId(command.Id), cancellationToken) is not { } session)
        {
            return storefront;
        }

        if (session.IsAwaitingPayment && await connector.GetAsync(cancellationToken) is { } ports)
        {
            var refreshed = await workflow.RefreshPaymentAsync(ports, session, cancellationToken);
            if (refreshed.IsSuccess)
            {
                await workflow.SaveAsync(cancellationToken);
            }
        }

        return session.OrderUrl ?? storefront;
    }
}
