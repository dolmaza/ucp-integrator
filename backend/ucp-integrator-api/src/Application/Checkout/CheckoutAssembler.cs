using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Ucp.Mapping;
using UcpIntegrator.Application.Ucp.Models.Catalog;
using UcpIntegrator.Application.Ucp.Models.Checkout;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.Application.Ucp.Negotiation;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Store;
using C = UcpIntegrator.Application.Ucp.UcpProtocol.Capabilities;

namespace UcpIntegrator.Application.Checkout;

/// <summary>Renders a checkout in UCP shape, with only the fields of the capabilities negotiated for this request.</summary>
internal static class CheckoutAssembler
{

    public static CheckoutResponse Build(UcpSession ucp, CheckoutState state, StoreSettings settings, IReadOnlyList<UcpMessage> messages)
    {
        var (session, cart) = (state.Session, state.Cart);
        string[] lineIds = [.. cart.Lines.Select(LineItemMapping.IdOf)];
        return new CheckoutResponse
        {
            Ucp = ucp.Metadata(C.Checkout, withPaymentHandlers: true),
            Id = session.Id.Value,
            Status = CheckoutStatusNames.ToWire(session.Status),
            Currency = cart.Currency,
            LineItems = [.. cart.Lines.Select(LineItemMapping.ToUcp)],
            Buyer = BuyerMapping.ToUcp(cart.Buyer, ucp.Has(C.BuyerIdentity)),
            Totals = TotalsMapping.ForCart(cart, ucp.Has(C.Fulfillment)),
            Messages = messages.Count > 0 ? messages : null,
            Links = Links(settings),
            ExpiresAt = session.IsTerminal || session.HasOrder ? null : UcpTime.Format(session.ExpiresAt),
            ContinueUrl = session.Status == CheckoutStatus.RequiresEscalation ? session.PaymentUrl ?? settings.Profile.StorefrontUrl : null,
            Order = session is { Status: CheckoutStatus.Completed, PlatformOrderRef: { } orderRef }
                ? new UcpOrderConfirmation(orderRef, session.OrderUrl ?? settings.Profile.StorefrontUrl ?? string.Empty, session.OrderLabel)
                : null,
            Fulfillment = ucp.Has(C.Fulfillment) ? Fulfillment(ucp, state, lineIds) : null,
            Discounts = ucp.Has(C.Discount)
                ? new UcpDiscounts
                {
                    Codes = state.RequestedCodes ?? [.. (cart.Discounts ?? []).Select(d => d.Code)],
                    Applied = TotalsMapping.Applied(cart),
                }
                : null,
        };
    }

    public static IReadOnlyList<UcpLink> Links(StoreSettings settings)
    {
        List<UcpLink> links = [];
        if (settings.Profile.TermsUrl is { } terms)
        {
            links.Add(new UcpLink("terms_of_service", terms));
        }

        if (settings.Profile.PrivacyUrl is { } privacy)
        {
            links.Add(new UcpLink("privacy_policy", privacy));
        }

        return links;
    }

    private static FulfillmentState Fulfillment(UcpSession ucp, CheckoutState state, IReadOnlyList<string> lineIds)
    {
        var cart = state.Cart;
        var shippingOptions = state.Options.Where(o => o.Kind == FulfillmentKind.Shipping).ToList();
        var pickupOptions = state.Options.Where(o => o.Kind == FulfillmentKind.Pickup).ToList();

        FulfillmentMethod method;
        if (state.Session.FulfillmentMethod == FulfillmentMethodType.Pickup)
        {
            var selected = pickupOptions.SingleOrDefault(o => o.Id == cart.SelectedFulfillmentOptionId)?.Id;
            method = new FulfillmentMethod
            {
                Id = "pickup_1",
                Type = "pickup",
                LineItemIds = lineIds,
                Destinations = [.. pickupOptions.Select(o => new FulfillmentDestination { Id = o.Id, Type = "business_location", Name = o.Title })],
                SelectedDestinationId = selected,
                Groups = [new FulfillmentGroup("group_1", lineIds, [.. pickupOptions.Select(View)], selected)],
            };
        }
        else
        {
            var destination = cart.ShippingAddress is { } address
                ? AddressMapping.ToShippingDestination(state.Session.ShippingDestinationId, address, ucp.Has(C.AddressDetails))
                : null;
            method = new FulfillmentMethod
            {
                Id = "shipping_1",
                Type = "shipping",
                LineItemIds = lineIds,
                Destinations = [.. Destinations(destination, cart.ShippingAddress, state.SavedAddresses, ucp.Has(C.AddressDetails))],
                SelectedDestinationId = destination?.Id,
                Groups =
                [
                    new FulfillmentGroup(
                        "group_1",
                        lineIds,
                        [.. shippingOptions.Select(View)],
                        shippingOptions.SingleOrDefault(o => o.Id == cart.SelectedFulfillmentOptionId)?.Id),
                ],
            };
        }

        List<FulfillmentAvailableMethod> available = [new("shipping", lineIds)];
        if (pickupOptions.Count > 0)
        {
            available.Add(new FulfillmentAvailableMethod("pickup", lineIds));
        }

        return new FulfillmentState([method], available);
    }

    /// <summary>The cart's address first, then each saved address of a linked buyer that is not that one, under <see cref="CheckoutWorkflow.SavedAddressId"/>.</summary>
    private static IEnumerable<FulfillmentDestination> Destinations(
        FulfillmentDestination? current, CanonicalAddress? currentAddress, IReadOnlyList<CanonicalAddress> saved, bool withDetails)
    {
        if (current is not null)
        {
            yield return current;
        }

        var offered = new HashSet<string>(StringComparer.Ordinal);
        foreach (var address in saved)
        {
            if (!AddressMapping.Same(currentAddress, address) && offered.Add(CheckoutWorkflow.SavedAddressId(address)))
            {
                yield return AddressMapping.ToShippingDestination(CheckoutWorkflow.SavedAddressId(address), address, withDetails);
            }
        }
    }

    private static FulfillmentOptionView View(FulfillmentOption option) =>
        new(option.Id, option.Title, [new UcpTotal("total", option.Price.AmountMinor)], option.Estimate is { Length: > 0 } estimate ? new DescriptionView(estimate) : null);
}
