using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Domain.Store;

public static class StoreSettingsErrors
{
    public static readonly Error NameRequired =
        Error.Validation("StoreSettings.NameRequired", "Give the store a name of at most 100 characters.");

    public static readonly Error CurrencyInvalid =
        Error.Validation("StoreSettings.CurrencyInvalid", "The currency must be a three-letter ISO 4217 code, such as GEL.");

    public static readonly Error UrlInvalid =
        Error.Validation("StoreSettings.UrlInvalid", "Store links must be absolute http(s) addresses without credentials.");

    public static readonly Error StaleRevision =
        Error.Conflict("StoreSettings.StaleRevision", "Someone else changed the store settings. Reload and apply your edits again.");
}
