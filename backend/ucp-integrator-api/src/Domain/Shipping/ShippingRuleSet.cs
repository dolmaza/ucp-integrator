using System.Text.RegularExpressions;
using UcpIntegrator.BuildingBlocks.Domain;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Domain.Shipping;

/// <summary>
/// The integrator's own shipping options, offered when the connector cannot quote fulfillment itself (PLAN §3.6).
/// Fees are itemized per option, as Georgian e-commerce law requires.
/// </summary>
public sealed partial class ShippingRuleSet : AggregateRoot<Guid>
{
    public const int MaxRates = 50;

    private ShippingRuleSet(Guid id, string currency, IReadOnlyList<ShippingRate> rates, DateTimeOffset now)
        : base(id)
    {
        Currency = currency;
        Rates = rates;
        UpdatedAt = now;
    }

    /// <summary>For EF Core materialization.</summary>
    private ShippingRuleSet()
        : base(Guid.Empty)
    {
        Currency = string.Empty;
        Rates = [];
    }

    public string Currency { get; private set; }

    public IReadOnlyList<ShippingRate> Rates { get; private set; }

    public int Revision { get; private set; } = 1;

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<ShippingRuleSet> Create(string currency, IReadOnlyList<ShippingRate> rates, DateTimeOffset now)
    {
        var checkedRates = Check(currency, rates);
        return checkedRates.IsFailure
            ? Result.Failure<ShippingRuleSet>(checkedRates.Error)
            : new ShippingRuleSet(Guid.CreateVersion7(), currency.ToUpperInvariant(), checkedRates.Value, now);
    }

    public Result EnsureRevision(int expectedRevision) =>
        expectedRevision == Revision ? Result.Success() : Result.Failure(ShippingRuleErrors.StaleRevision);

    public Result Replace(string currency, IReadOnlyList<ShippingRate> rates, DateTimeOffset now)
    {
        var checkedRates = Check(currency, rates);
        if (checkedRates.IsFailure)
        {
            return checkedRates;
        }

        Currency = currency.ToUpperInvariant();
        Rates = checkedRates.Value;
        UpdatedAt = now;
        Revision++;
        return Result.Success();
    }

    /// <summary>The options open to a buyer: pickups always, deliveries only once an address says where to.</summary>
    public IReadOnlyList<ShippingQuote> Quote(string currency, string? city, string? region, long subtotalMinor)
    {
        if (!string.Equals(currency, Currency, StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        var hasAddress = !string.IsNullOrWhiteSpace(city) || !string.IsNullOrWhiteSpace(region);
        return
        [
            .. Rates
                .Where(r => (r.Kind == ShippingRateKind.Pickup || hasAddress) && r.Serves(city, region))
                .Select(r => new ShippingQuote(r, r.PriceFor(subtotalMinor))),
        ];
    }

    private static Result<IReadOnlyList<ShippingRate>> Check(string currency, IReadOnlyList<ShippingRate> rates)
    {
        if (currency.Length != 3 || !currency.All(char.IsAsciiLetter))
        {
            return ShippingRuleErrors.CurrencyInvalid;
        }

        if (rates.Count > MaxRates)
        {
            return ShippingRuleErrors.TooManyRates;
        }

        List<ShippingRate> normalized = [];
        foreach (var rate in rates)
        {
            var id = rate.Id.Trim();
            var title = rate.Title.Trim();
            string[] areas = [.. rate.Areas.Select(a => a.Trim()).Where(a => a.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];
            if (!IdPattern().IsMatch(id) || id.Length > ShippingRate.MaxIdLength)
            {
                return ShippingRuleErrors.IdInvalid;
            }

            if (title.Length is 0 or > ShippingRate.MaxTextLength
                || rate.Estimate?.Length > ShippingRate.MaxTextLength
                || rate.PickupAddress?.Length > ShippingRate.MaxTextLength
                || areas.Length > ShippingRate.MaxAreas
                || areas.Any(a => a.Length > ShippingRate.MaxTextLength))
            {
                return ShippingRuleErrors.TextInvalid;
            }

            if (rate.PriceMinor < 0 || rate.FreeFromMinor < 0)
            {
                return ShippingRuleErrors.AmountInvalid;
            }

            normalized.Add(rate with
            {
                Id = id,
                Title = title,
                Areas = areas,
                Estimate = string.IsNullOrWhiteSpace(rate.Estimate) ? null : rate.Estimate.Trim(),
                PickupAddress = string.IsNullOrWhiteSpace(rate.PickupAddress) ? null : rate.PickupAddress.Trim(),
            });
        }

        return normalized.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() == normalized.Count
            ? normalized
            : ShippingRuleErrors.DuplicateId;
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9_-]*$")]
    private static partial Regex IdPattern();
}
