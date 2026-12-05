using Microsoft.Extensions.Logging;
using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Shipping;

namespace UcpIntegrator.Application.Ucp.Shopping;

/// <summary>
/// Fulfillment options: the platform's own quote when the connector has one, otherwise the integrator's fallback
/// rules (PLAN §3.6). A rule-based choice is handed to the platform with its title and fee.
/// </summary>
internal sealed class FulfillmentQuoter(IShippingRuleSetRepository rules, ILogger<FulfillmentQuoter> logger)
{
    private ShippingRuleSet? _ruleSet;
    private bool _ruleSetLoaded;

    public async Task<Result<IReadOnlyList<FulfillmentOption>>> OptionsAsync(CommercePorts ports, CanonicalCart cart, CancellationToken cancellationToken)
    {
        if (ports.Fulfillment is { } platform)
        {
            var quoted = await platform.GetOptionsAsync(new CartRefInput(cart.Ref), cancellationToken);
            if (quoted.IsSuccess)
            {
                return Result.Success(quoted.Value.Options);
            }

            return PlatformFailures.IsRefusal(quoted.Error)
                ? Result.Success<IReadOnlyList<FulfillmentOption>>([])
                : PlatformFailures.Unavailable(logger, "fulfillment.getOptions", quoted.Error);
        }

        if (!_ruleSetLoaded)
        {
            _ruleSet = await rules.GetAsync(cancellationToken);
            _ruleSetLoaded = true;
        }

        if (_ruleSet is null)
        {
            return Result.Success<IReadOnlyList<FulfillmentOption>>([]);
        }

        var quotes = _ruleSet.Quote(cart.Currency, cart.ShippingAddress?.City, cart.ShippingAddress?.Region, cart.Subtotal.AmountMinor);
        return quotes.Select(q => new FulfillmentOption(
                q.Rate.Id,
                q.Rate.Title,
                q.Rate.Kind == ShippingRateKind.Pickup ? FulfillmentKind.Pickup : FulfillmentKind.Shipping,
                new Money(q.PriceMinor, cart.Currency),
                q.Rate.Kind == ShippingRateKind.Pickup ? q.Rate.PickupAddress ?? q.Rate.Estimate : q.Rate.Estimate))
            .ToList();
    }

    /// <returns>The cart with the option selected, or a refusal error the caller turns into a message.</returns>
    public async Task<Result<CanonicalCart>> SelectAsync(CommercePorts ports, CanonicalCart cart, FulfillmentOption option, CancellationToken cancellationToken)
    {
        var input = ports.Fulfillment is null
            ? new SelectFulfillmentOptionInput(cart.Ref, option.Id, option.Title, option.Price)
            : new SelectFulfillmentOptionInput(cart.Ref, option.Id);
        var selected = await ports.Cart.SelectFulfillmentOptionAsync(input, cancellationToken);
        return selected.IsSuccess || PlatformFailures.IsRefusal(selected.Error)
            ? selected
            : PlatformFailures.Unavailable(logger, "cart.selectFulfillmentOption", selected.Error);
    }
}
