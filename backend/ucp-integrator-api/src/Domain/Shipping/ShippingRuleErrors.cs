using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Domain.Shipping;

public static class ShippingRuleErrors
{
    public static readonly Error CurrencyInvalid =
        Error.Validation("ShippingRules.CurrencyInvalid", "The currency must be a three-letter ISO 4217 code, such as GEL.");

    public static readonly Error TooManyRates =
        Error.Validation("ShippingRules.TooManyRates", "Offer at most 50 shipping options.");

    public static readonly Error IdInvalid =
        Error.Validation("ShippingRules.IdInvalid", "Each option needs an id of lowercase letters, digits, '-' or '_', at most 64 characters.");

    public static readonly Error DuplicateId =
        Error.Validation("ShippingRules.DuplicateId", "Two options share an id; each needs its own.");

    public static readonly Error TextInvalid =
        Error.Validation("ShippingRules.TextInvalid", "Each option needs a title; titles, areas, estimates and addresses are at most 200 characters.");

    public static readonly Error AmountInvalid =
        Error.Validation("ShippingRules.AmountInvalid", "Prices and free-shipping thresholds cannot be negative.");

    public static readonly Error StaleRevision =
        Error.Conflict("ShippingRules.StaleRevision", "Someone else changed the shipping rules. Reload and apply your edits again.");
}
