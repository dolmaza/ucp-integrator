using Microsoft.Extensions.Logging;
using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Ap2;
using UcpIntegrator.Application.Payments;
using UcpIntegrator.Application.Store;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Models.Checkout;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.Application.Ucp.Negotiation;
using UcpIntegrator.Application.Ucp.Shopping;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Connectors.Definitions;
using C = UcpIntegrator.Application.Ucp.UcpProtocol.Capabilities;

namespace UcpIntegrator.Application.Checkout.Commands.CompleteCheckout;

/// <summary>
/// Complete Checkout (PLAN §3.3, ADR-0005): re-validate the cart, verify the buyer's AP2 mandate when negotiated,
/// place a pending order on the platform, then pay it through the chosen handler and map the outcome. Paid or
/// accepted for later completes the checkout; a payment page escalates to the buyer through <c>continue_url</c>;
/// a decline leaves the order waiting and the checkout ready to be completed another way.
/// </summary>
internal sealed partial class CompleteCheckoutCommandHandler(
    CheckoutWorkflow workflow,
    ICheckoutSessionRepository sessions,
    StoreSettingsProvider store,
    PaymentSettingsProvider payments,
    CheckoutMandateVerifier mandates,
    MerchantAuthorization merchantAuthorization,
    SavedCardGuard savedCards,
    ISavedCardNotifier notifier,
    ICompletionAudit completions,
    ILogger<CompleteCheckoutCommandHandler> logger)
    : ICommandHandler<CompleteCheckoutCommand, UcpOutcome<CheckoutResponse>>
{
    public async Task<Result<UcpOutcome<CheckoutResponse>>> HandleAsync(CompleteCheckoutCommand command, CancellationToken cancellationToken)
    {
        var ucp = command.Ucp;
        var session = await sessions.GetAsync(new CheckoutSessionId(command.Id), cancellationToken);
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

        // Completing again answers the same order: a retried or replayed completion must not pay twice.
        if (session.Status == CheckoutStatus.Completed)
        {
            return await TerminalAsync(ucp, session, [], cancellationToken);
        }

        if (session.Status == CheckoutStatus.Canceled)
        {
            return await TerminalAsync(ucp, session, [CheckoutWorkflow.StateRefusal(CheckoutErrors.AlreadyCanceled)], cancellationToken);
        }

        var loaded = await workflow.LoadAsync(ucp, session, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        if (loaded.Value is not { } state)
        {
            session.Cancel(workflow.Now);
            return await TerminalAsync(
                ucp, session, [UcpMessage.Error(UcpErrorCodes.NotFound, "The store no longer holds this checkout's cart.", UcpSeverity.Unrecoverable)],
                cancellationToken);
        }

        // The buyer may still be paying on the platform's page: answer that escalation again rather than start a second
        // payment beside it. The checkout completes once the platform confirms it, or is canceled to pay another way.
        if (session.IsAwaitingPayment)
        {
            return await AnswerAsync(ucp, state, [CompletionRefusals.PaymentPending()], cancellationToken);
        }

        // AP2 belongs to the checkout, not to this request: once negotiated on it, dropping the capability here does
        // not drop the buyer's approval.
        var mandate = command.Request.Ap2?.CheckoutMandate;
        if ((ucp.Has(C.Ap2Mandate) || session.Ap2Negotiated) && string.IsNullOrWhiteSpace(mandate))
        {
            return await AnswerAsync(
                ucp, state, [ucp.Has(C.Ap2Mandate) ? CompletionRefusals.MandateRequired : CompletionRefusals.MandateStillRequired], cancellationToken);
        }

        // Re-validate: the cart as the platform holds it now must be ready, or the answer says what is missing.
        if (session.IsAssessable)
        {
            var assessed = await workflow.RespondAsync(ucp, state, [], cancellationToken);
            if (assessed.IsFailure || session.Status != CheckoutStatus.ReadyForComplete)
            {
                return assessed.IsFailure ? assessed.Error : UcpOutcomes.Accept(assessed.Value);
            }
        }

        var (instrument, handler, instrumentProblem) = SelectInstrument(ucp, command.Request.Payment);
        if (instrumentProblem is not null)
        {
            return await AnswerAsync(ucp, state, [instrumentProblem], cancellationToken);
        }

        var settings = await payments.CurrentAsync(cancellationToken);
        if (!string.IsNullOrWhiteSpace(mandate))
        {
            // A mandate that is sent is always checked, whether or not this request negotiated AP2.
            var failure = await VerifyMandateAsync(ucp, state, mandate, handler!, cancellationToken);
            if (failure is not null)
            {
                return await AnswerAsync(ucp, state, [CompletionRefusals.Mandate(failure)], cancellationToken);
            }
        }
        else if (settings.RequiresMandate(handler!.Path))
        {
            // The store takes this payment only with the buyer's signed approval, whatever the agent negotiated.
            return await AnswerAsync(
                ucp, state,
                [
                    handler.Path == PaymentPath.SavedToken
                        ? CompletionRefusals.Instrument("A saved card pays only under an AP2 mandate the buyer approved; negotiate AP2.")
                        : CompletionRefusals.MandateRequiredByStore,
                ],
                cancellationToken);
        }

        LinkedIdentity? buyer = null;
        if (handler!.Path == PaymentPath.SavedToken)
        {
            var guarded = await savedCards.CheckAsync(ucp, state, instrument!.Id!, settings, cancellationToken);
            if (guarded.IsFailure)
            {
                return guarded.Error;
            }

            if (guarded.Value.Refusal is { } refusal)
            {
                return await AnswerAsync(ucp, state, [refusal], cancellationToken);
            }

            buyer = guarded.Value.Buyer;
        }

        var begun = session.BeginCompletion(workflow.Now);
        if (begun.IsFailure)
        {
            return await AnswerAsync(ucp, state, [CheckoutWorkflow.StateRefusal(begun.Error)], cancellationToken);
        }

        if (buyer is not null)
        {
            session.ReserveCharge(handler.Path, buyer.Id, buyer.CustomerRef, state.Cart.Total.AmountMinor, workflow.Now);
        }

        // The attempt's audit entry is saved with the claim, and with every save after it: a payment attempt is never
        // stored without one, whatever happens to the process next (security review M10).
        completions.Track(session.Id.Value, session.AgentProfileUrl, buyer is not null, () => CheckoutStatusNames.ToWire(session.Status));

        // Claim the session before touching the platform: a concurrent completion fails here, not after a second order.
        var claimed = await workflow.SaveAsync(cancellationToken);
        if (claimed.IsFailure)
        {
            return claimed.Error;
        }

        if (buyer is not null
            && await savedCards.ConfirmReservationAsync(buyer, session.Id, state.Cart.Total.AmountMinor, settings, cancellationToken) is { } overLimit)
        {
            session.AbandonCompletion(workflow.Now);
            var released = await workflow.SaveAsync(cancellationToken);
            return released.IsFailure ? released.Error : await AnswerAsync(ucp, state, [overLimit], cancellationToken);
        }

        if (!session.HasOrder)
        {
            var placed = await PlaceOrderAsync(ucp, state, command.PaymentReturnUrl, cancellationToken);
            if (placed.IsFailure)
            {
                return placed.Error;
            }

            if (placed.Value is { } refusal)
            {
                return await AnswerAsync(ucp, state, [refusal], cancellationToken);
            }
        }

        var paid = await PayAsync(ucp, session, instrument!, handler, command.PaymentReturnUrl, cancellationToken);
        if (paid.IsFailure)
        {
            session.PaymentFailed(workflow.Now);
            await workflow.SaveAsync(cancellationToken);
            return paid.Error;
        }

        List<UcpMessage> messages = [];
        var outcome = paid.Value;
        switch (outcome.Status)
        {
            case PaymentOutcomeStatus.Paid:
            case PaymentOutcomeStatus.Deferred:
                session.Complete(handler.Path, handler.Id, state.Cart.Total.AmountMinor, buyer?.Id, workflow.Now);
                break;
            case PaymentOutcomeStatus.Redirect when outcome.RedirectUrl is { Length: > 0 } url:
                session.AwaitPayment(handler.Path, handler.Id, url, workflow.Now);
                messages.Add(CompletionRefusals.PaymentPending());
                break;
            default:
                session.PaymentFailed(workflow.Now);
                messages.Add(CompletionRefusals.PaymentFailed(outcome.FailureReason));
                break;
        }

        var answer = await AnswerAsync(ucp, state, messages, cancellationToken);
        if (buyer is not null && session.Status == CheckoutStatus.Completed && answer.IsSuccess)
        {
            await notifier.NotifyChargedAsync(buyer, session.PlatformOrderRef!, state.Cart.Total, cancellationToken);
        }

        return answer;
    }

    /// <summary>The instrument to pay with (the selected one, or the only one) and the offered handler it names.</summary>
    private static (PaymentInstrumentRequest? Instrument, OfferedHandler? Handler, UcpMessage? Problem) SelectInstrument(
        UcpSession ucp, CompletePayment? payment)
    {
        var instruments = payment?.Instruments ?? [];
        if (instruments.Count == 0)
        {
            return (null, null, UcpMessage.Error(UcpErrorCodes.Missing, "Choose how to pay: send one payment instrument.", UcpSeverity.Recoverable, CompletionRefusals.PaymentPath));
        }

        var selected = instruments.Where(i => i.Selected == true).ToList();
        if (selected.Count > 1 || (selected.Count == 0 && instruments.Count > 1))
        {
            return (null, null, CompletionRefusals.Instrument("Select exactly one payment instrument (`selected: true`)."));
        }

        var instrument = selected.Count == 1 ? selected[0] : instruments[0];
        var handler = ucp.PaymentHandlers.FirstOrDefault(h => string.Equals(h.Id, instrument.HandlerId, StringComparison.Ordinal));
        if (handler is null)
        {
            var offered = string.Join(", ", ucp.PaymentHandlers.Select(h => h.Id));
            return (null, null, CompletionRefusals.Instrument(
                offered.Length == 0 ? "The store offers no payment handler yet." : $"The store does not offer that payment handler. It offers: {offered}."));
        }

        if (instrument.Type is { } type && !string.Equals(type, handler.InstrumentType, StringComparison.Ordinal))
        {
            return (null, null, CompletionRefusals.Instrument($"Handler `{handler.Id}` takes `{handler.InstrumentType}` instruments."));
        }

        return handler.Path switch
        {
            PaymentPath.WalletToken when string.IsNullOrWhiteSpace(instrument.Credential?.Token) =>
                (null, null, CompletionRefusals.Instrument("A wallet payment needs the wallet's token in `credential.token`.")),
            PaymentPath.SavedToken when string.IsNullOrWhiteSpace(instrument.Id) =>
                (null, null, CompletionRefusals.Instrument("Name the saved card by its `id`.")),
            _ => (instrument, handler, null),
        };
    }

    /// <summary>
    /// The mandate must verify, approve a checkout this business signed with the terms the checkout has now, and stay
    /// within the open mandate's constraints. A saved card additionally needs an autonomous (open, then closed) mandate.
    /// </summary>
    private async Task<Ap2Failure?> VerifyMandateAsync(
        UcpSession ucp, CheckoutState state, string mandate, OfferedHandler handler, CancellationToken cancellationToken)
    {
        var settings = await store.CurrentAsync(cancellationToken);
        var hosts = MerchantHosts(settings.Profile.StorefrontUrl);
        var verified = await mandates.VerifyAsync(mandate, new Uri(ucp.AgentProfileUrl), hosts, cancellationToken);
        if (verified.Failure is not null)
        {
            return verified.Failure;
        }

        var approved = await merchantAuthorization.VerifyCheckoutJwtAsync(verified.Mandate!.CheckoutJwt, cancellationToken);
        if (approved.Failure is not null)
        {
            return approved.Failure;
        }

        var current = CheckoutWorkflow.ToJson(CheckoutAssembler.Build(ucp, state, settings, []));
        if (CheckoutTerms.Difference(approved.Checkout!, current) is { } difference)
        {
            return Ap2Failure.ScopeMismatch(difference + " Ask the buyer to approve the checkout as it is now.");
        }

        var constraints = MandateConstraints.Evaluate(verified.Mandate.OpenMandates, approved.Checkout!, hosts);
        if (constraints is not null)
        {
            return constraints;
        }

        return handler.Path == PaymentPath.SavedToken ? SavedCardMandate.Check(verified.Mandate, workflow.Now) : null;
    }

    private HashSet<string> MerchantHosts(string? storefrontUrl)
    {
        HashSet<string> hosts = new(StringComparer.OrdinalIgnoreCase);
        foreach (var url in new[] { storefrontUrl, workflow.Options.PublicBaseUrl })
        {
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                hosts.Add(uri.Host);
            }
        }

        return hosts;
    }

    private static string FirstUrl(params string?[] urls) => urls.First(u => !string.IsNullOrWhiteSpace(u))!;

    /// <returns>Null when the order is placed and saved with its snapshot; else the message refusing it.</returns>
    /// <param name="fallbackUrl">The order's permalink when neither the platform nor the store has a page for it: the gateway's return page.</param>
    private async Task<Result<UcpMessage?>> PlaceOrderAsync(UcpSession ucp, CheckoutState state, string fallbackUrl, CancellationToken cancellationToken)
    {
        var session = state.Session;
        var order = await ucp.Ports.Order.PlacePendingAsync(new PlacePendingOrderInput(state.Cart.Ref), cancellationToken);
        if (order.IsFailure)
        {
            session.AbandonCompletion(workflow.Now);
            var saved = await workflow.SaveAsync(cancellationToken);
            if (saved.IsFailure)
            {
                return saved.Error;
            }

            if (!PlatformFailures.IsRefusal(order.Error))
            {
                return PlatformFailures.Unavailable(logger, "order.placePending", order.Error);
            }

            return order.Error.Is(CanonicalErrorCode.OutOfStock)
                ? UcpMessage.Error(UcpErrorCodes.OutOfStock, "Some items sold out before the order was placed.", UcpSeverity.Recoverable, CheckoutPaths.LineItems)
                : UcpMessage.Error(UcpErrorCodes.InvalidState, "The store did not accept the order. Review the checkout and try again.", UcpSeverity.Recoverable);
        }

        var storefront = (await store.CurrentAsync(cancellationToken)).Profile.StorefrontUrl;
        var placed = session.RecordOrder(order.Value.Ref, order.Value.Number, FirstUrl(order.Value.Url, storefront, fallbackUrl), workflow.Now);
        if (placed.IsFailure)
        {
            return placed.Error;
        }

        workflow.Snapshot(state);
        var recorded = await workflow.SaveAsync(cancellationToken);
        if (recorded.IsFailure)
        {
            // The platform holds an order this session failed to record; it is found by its ref when reconciled (Phase 6).
            LogOrderUnrecorded(logger, order.Value.Ref, session.Id.Value);
            return recorded.Error;
        }

        return Result.Success<UcpMessage?>(null);
    }

    private static async Task<Result<PaymentOutcome>> PayAsync(
        UcpSession ucp, CheckoutSession session, PaymentInstrumentRequest instrument, OfferedHandler handler, string returnUrl,
        CancellationToken cancellationToken)
    {
        var orderRef = session.PlatformOrderRef!;
        var paid = handler.Path switch
        {
            PaymentPath.SavedToken => await ucp.Ports.Payment.PayWithSavedTokenAsync(new PayWithSavedTokenInput(orderRef, instrument.Id!), cancellationToken),
            PaymentPath.WalletToken => await ucp.Ports.Payment.PayAsync(
                new PayInput(orderRef, new PaymentInstrument(PaymentInstrumentType.WalletToken, instrument.Credential!.Token, handler.Name)), cancellationToken),
            PaymentPath.CashOnDelivery => await ucp.Ports.Payment.PayAsync(
                new PayInput(orderRef, new PaymentInstrument(PaymentInstrumentType.CashOnDelivery)), cancellationToken),
            _ => await ucp.Ports.Payment.PayAsync(new PayInput(orderRef, new PaymentInstrument(PaymentInstrumentType.HostedPage), returnUrl), cancellationToken),
        };

        // A platform that refuses the payment outright declined it; anything else is the platform failing.
        return paid.IsFailure && PlatformFailures.IsRefusal(paid.Error)
            ? new PaymentOutcome(PaymentOutcomeStatus.Failed, FailureReason: paid.Error.Message)
            : paid;
    }

    private async Task<Result<UcpOutcome<CheckoutResponse>>> AnswerAsync(
        UcpSession ucp, CheckoutState state, IReadOnlyList<UcpMessage> messages, CancellationToken cancellationToken)
    {
        var response = await workflow.RespondAsync(ucp, state, messages, cancellationToken);
        return response.IsFailure ? response.Error : UcpOutcomes.Accept(response.Value);
    }

    private async Task<Result<UcpOutcome<CheckoutResponse>>> TerminalAsync(
        UcpSession ucp, CheckoutSession session, IReadOnlyList<UcpMessage> messages, CancellationToken cancellationToken)
    {
        var response = await workflow.RespondTerminalAsync(ucp, session, messages, cancellationToken);
        return response.IsFailure ? response.Error : UcpOutcomes.Accept(response.Value);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The platform placed order {OrderRef} but checkout {CheckoutId} could not record it")]
    private static partial void LogOrderUnrecorded(ILogger logger, string orderRef, string checkoutId);
}
