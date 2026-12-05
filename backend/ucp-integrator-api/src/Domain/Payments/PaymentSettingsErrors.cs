using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Domain.Payments;

public static class PaymentSettingsErrors
{
    public static readonly Error StaleRevision = Error.Conflict(
        "PaymentSettings.StaleRevision", "Someone else changed the payment settings. Reload and apply your edits again.");

    public static readonly Error WalletHandlerRequired = Error.Validation(
        "PaymentSettings.WalletHandlerRequired", "Describe the wallet handler before offering wallet payments.");

    public static readonly Error WalletNameInvalid = Error.Validation(
        "PaymentSettings.WalletNameInvalid", "The wallet handler name is a reverse domain name, such as com.google.pay.");

    public static readonly Error WalletVersionInvalid = Error.Validation(
        "PaymentSettings.WalletVersionInvalid", "The wallet handler version is a date, YYYY-MM-DD.");

    public static readonly Error WalletUrlInvalid = Error.Validation(
        "PaymentSettings.WalletUrlInvalid", "The wallet handler's spec and schema are https addresses.");

    public static readonly Error WalletConfigInvalid = Error.Validation(
        "PaymentSettings.WalletConfigInvalid", $"The wallet handler configuration is a JSON object of at most {WalletHandler.MaxConfigLength / 1024} KB.");

    public static readonly Error SavedCardLimitsInvalid = Error.Validation(
        "PaymentSettings.SavedCardLimitsInvalid", "Saved-card limits are positive, and the daily limit is at least the per-order limit.");

    public static readonly Error CategoriesInvalid = Error.Validation(
        "PaymentSettings.CategoriesInvalid",
        $"List at most {PaymentSettings.MaxCategories} categories of at most {PaymentSettings.MaxCategoryLength} characters each.");

    public static readonly Error LiabilityNotAccepted = Error.Validation(
        "PaymentSettings.LiabilityNotAccepted", "Accept the saved-card liability terms to turn saved-card payments on.");
}
