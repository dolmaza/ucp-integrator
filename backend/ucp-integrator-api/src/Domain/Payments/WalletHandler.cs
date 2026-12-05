using System.Text.Json;
using System.Text.RegularExpressions;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Domain.Payments;

/// <summary>
/// How the store declares its wallet handler (payment_handler.json, business_schema): the wallet's own handler name,
/// the version and documents it publishes, and the merchant's configuration for it (merchant id, the PSP's gateway
/// parameters). These come from the wallet and the store's PSP, so the Admin enters them.
/// </summary>
public sealed partial record WalletHandler(string Name, string Version, string SpecUrl, string SchemaUrl, string ConfigJson)
{
    public const string DefaultName = "com.google.pay";
    public const int MaxConfigLength = 8 * 1024;
    public const int MaxUrlLength = 2048;

    public static Result<WalletHandler> Create(string name, string version, string specUrl, string schemaUrl, string? configJson)
    {
        name = name.Trim();
        version = version.Trim();
        configJson = string.IsNullOrWhiteSpace(configJson) ? "{}" : configJson.Trim();
        if (!ReverseDomain().IsMatch(name) || name.Length > 128)
        {
            return Result.Failure<WalletHandler>(PaymentSettingsErrors.WalletNameInvalid);
        }

        if (!DateVersion().IsMatch(version))
        {
            return Result.Failure<WalletHandler>(PaymentSettingsErrors.WalletVersionInvalid);
        }

        if (!IsHttps(specUrl) || !IsHttps(schemaUrl))
        {
            return Result.Failure<WalletHandler>(PaymentSettingsErrors.WalletUrlInvalid);
        }

        if (configJson.Length > MaxConfigLength || !IsObject(configJson))
        {
            return Result.Failure<WalletHandler>(PaymentSettingsErrors.WalletConfigInvalid);
        }

        return new WalletHandler(name, version, specUrl.Trim(), schemaUrl.Trim(), configJson);
    }

    private static bool IsHttps(string url) =>
        url.Length <= MaxUrlLength && Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

    private static bool IsObject(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 16 });
            return document.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    [GeneratedRegex(@"^[a-z](?:[a-z0-9-]*[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9_-]*[a-z0-9_])?)+$")]
    private static partial Regex ReverseDomain();

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$")]
    private static partial Regex DateVersion();
}
