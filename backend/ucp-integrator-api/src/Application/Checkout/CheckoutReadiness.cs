using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.Application.Ucp.Negotiation;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Store;
using C = UcpIntegrator.Application.Ucp.UcpProtocol.Capabilities;
using Codes = UcpIntegrator.Application.Ucp.UcpErrorCodes;

namespace UcpIntegrator.Application.Checkout;

/// <summary>
/// Decides whether an open checkout is ready to complete. What the agent can supply through the negotiated
/// capabilities is a recoverable error; what it can't (an extension it didn't negotiate) escalates to the buyer.
/// </summary>
internal static class CheckoutReadiness
{
    public static (CheckoutStatus Status, IReadOnlyList<UcpMessage> Messages) Assess(UcpSession ucp, CheckoutState state, BuyerFieldRequirements fields)
    {
        List<UcpMessage> messages = [];
        var cart = state.Cart;

        if (cart.Lines.Count == 0)
        {
            messages.Add(Missing("Add at least one item.", CheckoutPaths.LineItems));
        }

        AssessBuyer(ucp, cart.Buyer, fields, messages);
        AssessFulfillment(ucp, state, fields, messages);

        var errors = messages.Where(m => m.Type == "error").ToList();
        var status = errors.Any(m => m.Severity is UcpSeverity.RequiresBuyerInput or UcpSeverity.RequiresBuyerReview)
            ? CheckoutStatus.RequiresEscalation
            : errors.Count > 0 ? CheckoutStatus.Incomplete : CheckoutStatus.ReadyForComplete;
        return (status, messages);
    }

    private static void AssessBuyer(UcpSession ucp, BuyerIdentity? buyer, BuyerFieldRequirements fields, List<UcpMessage> messages)
    {
        var hasEmail = buyer?.Email is not null;
        var hasPhone = buyer?.Phone is not null;
        switch (fields.Contact)
        {
            case ContactRequirement.EmailOrPhone when !hasEmail && !hasPhone:
                messages.Add(Missing("Provide the buyer's email address or phone number.", CheckoutPaths.BuyerEmail));
                break;
            case ContactRequirement.Email or ContactRequirement.EmailAndPhone when !hasEmail:
                messages.Add(Missing("Provide the buyer's email address.", CheckoutPaths.BuyerEmail));
                break;
        }

        if (fields.Contact is ContactRequirement.Phone or ContactRequirement.EmailAndPhone && !hasPhone)
        {
            messages.Add(Missing("Provide the buyer's phone number.", CheckoutPaths.BuyerPhone));
        }

        if (fields.FullName && buyer?.FullName is null)
        {
            messages.Add(Missing("Provide the buyer's name.", CheckoutPaths.BuyerFirstName));
        }

        if (fields.PersonalId && buyer?.PersonalId is null && buyer?.PassportNo is null)
        {
            messages.Add(ucp.Has(C.BuyerIdentity)
                ? Missing("Provide the buyer's personal ID number or passport number.", CheckoutPaths.BuyerPersonalId)
                : BuyerInput("The store needs the buyer's personal ID number, which only the store's checkout page can collect."));
        }
    }

    private static void AssessFulfillment(UcpSession ucp, CheckoutState state, BuyerFieldRequirements fields, List<UcpMessage> messages)
    {
        if (!ucp.Has(C.Fulfillment))
        {
            messages.Add(BuyerInput("Delivery details can only be given on the store's checkout page."));
            return;
        }

        var cart = state.Cart;
        var kind = state.Session.FulfillmentMethod == FulfillmentMethodType.Pickup ? FulfillmentKind.Pickup : FulfillmentKind.Shipping;
        var offered = state.Options.Where(o => o.Kind == kind).ToList();
        var selected = offered.SingleOrDefault(o => o.Id == cart.SelectedFulfillmentOptionId);

        if (kind == FulfillmentKind.Shipping)
        {
            if (cart.ShippingAddress is not { } address)
            {
                messages.Add(Missing("Provide a shipping address.", CheckoutPaths.Destinations));
                return;
            }

            AssessAddressDetails(ucp, address, fields, messages);
            if (offered.Count == 0)
            {
                messages.Add(UcpMessage.Error(
                    Codes.AddressUndeliverable, "The store does not deliver to this address.", UcpSeverity.Recoverable, CheckoutPaths.Destination));
                return;
            }
        }
        else if (offered.Count == 0)
        {
            messages.Add(UcpMessage.Error(
                Codes.FulfillmentOptionUnavailable, "The store offers no pickup for this order.", UcpSeverity.Recoverable, CheckoutPaths.Method));
            return;
        }

        if (selected is null)
        {
            messages.Add(Missing(
                kind == FulfillmentKind.Pickup ? "Choose a pickup location." : "Choose a shipping option.", CheckoutPaths.SelectedOption));
        }
    }

    private static void AssessAddressDetails(UcpSession ucp, CanonicalAddress address, BuyerFieldRequirements fields, List<UcpMessage> messages)
    {
        var withDetails = ucp.Has(C.AddressDetails);
        if (fields.District && address.District is null)
        {
            messages.Add(withDetails
                ? Missing("Provide the district of the shipping address.", CheckoutPaths.Destination + ".district")
                : BuyerInput("The store needs the delivery district, which only the store's checkout page can collect."));
        }

        if (fields.Landmark && address.Landmark is null)
        {
            messages.Add(withDetails
                ? Missing("Provide a landmark near the shipping address.", CheckoutPaths.Destination + ".landmark")
                : BuyerInput("The store needs a delivery landmark, which only the store's checkout page can collect."));
        }
    }

    private static UcpMessage Missing(string content, string path) => UcpMessage.Error(Codes.Missing, content, UcpSeverity.Recoverable, path);

    private static UcpMessage BuyerInput(string content) => UcpMessage.Error("buyer_input_required", content, UcpSeverity.RequiresBuyerInput);
}
