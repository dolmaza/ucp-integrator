using System.Text.Json.Nodes;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Domain.Connectors.Manifest;
using UcpIntegrator.Domain.Payments;

namespace UcpIntegrator.Application.Payments;

/// <summary>A payment handler the store offers: its rDNS name, the instance id instruments name, and the path it pays through.</summary>
/// <param name="InstrumentType">The <c>type</c> an instrument for this handler carries.</param>
public sealed record OfferedHandler(string Name, string Id, PaymentPath Path, string InstrumentType, JsonObject Declaration);

/// <summary>
/// The payment handlers the store advertises (ADR-0005), in <c>ucp.payment_handlers</c> of the profile and of every
/// checkout: one per payment path that the published connector carries and the Admin switched on. Three are this
/// gateway's own (hosted page, cash on delivery, saved card); the wallet is whatever wallet the Admin declares.
/// </summary>
public static class PaymentHandlers
{
    public const string HostedPageId = "hosted_page";
    public const string WalletId = "wallet";
    public const string CashOnDeliveryId = "cash_on_delivery";
    public const string SavedCardId = "saved_card";

    public const string HostedPageName = UcpProtocol.VendorNamespace + ".payment.hosted_page";
    public const string CashOnDeliveryName = UcpProtocol.VendorNamespace + ".payment.cash_on_delivery";
    public const string SavedCardName = UcpProtocol.VendorNamespace + ".payment.saved_card";

    public const string OffsiteInstrument = "offsite";
    public const string CashOnDeliveryInstrument = "cash_on_delivery";
    public const string CardInstrument = "card";

    public static IReadOnlyList<OfferedHandler> Offered(ConnectorManifest? manifest, PaymentSettings settings)
    {
        if (manifest is not { MissingRequiredOperations.Count: 0 })
        {
            return [];
        }

        bool Offers(PaymentPath path) => manifest.PaymentPaths.Contains(path) && settings.IsEnabled(path);

        List<OfferedHandler> offered = [];
        if (Offers(PaymentPath.HostedPage))
        {
            offered.Add(NeedingMandate(Vendor(HostedPageName, HostedPageId, PaymentPath.HostedPage, OffsiteInstrument, "payment/hosted_page.json")));
        }

        if (Offers(PaymentPath.WalletToken) && settings.Wallet is { } wallet)
        {
            var declaration = new JsonObject
            {
                ["id"] = WalletId,
                ["version"] = wallet.Version,
                ["spec"] = wallet.SpecUrl,
                ["schema"] = wallet.SchemaUrl,
                ["available_instruments"] = new JsonArray(new JsonObject { ["type"] = CardInstrument }),
            };
            if (JsonNode.Parse(wallet.ConfigJson) is JsonObject { Count: > 0 } config)
            {
                declaration["config"] = config;
            }

            offered.Add(new OfferedHandler(wallet.Name, WalletId, PaymentPath.WalletToken, CardInstrument, declaration));
        }

        if (Offers(PaymentPath.CashOnDelivery))
        {
            offered.Add(NeedingMandate(
                Vendor(CashOnDeliveryName, CashOnDeliveryId, PaymentPath.CashOnDelivery, CashOnDeliveryInstrument, "payment/cash_on_delivery.json")));
        }

        if (Offers(PaymentPath.SavedToken))
        {
            offered.Add(NeedingMandate(Vendor(SavedCardName, SavedCardId, PaymentPath.SavedToken, CardInstrument, "payment/saved_card.json")));
        }

        return offered;

        // Says so in the handler's declaration, so an agent knows before it tries. A wallet's `config` belongs to the
        // wallet's own schema and is left alone: there the refusal at completion says it.
        OfferedHandler NeedingMandate(OfferedHandler handler)
        {
            if (settings.RequiresMandate(handler.Path))
            {
                handler.Declaration["config"] = new JsonObject { ["requires"] = new JsonArray(UcpProtocol.Capabilities.Ap2Mandate) };
            }

            return handler;
        }
    }

    /// <summary>The wire form: handlers grouped by name (payment_handler.json, business and response schema).</summary>
    public static Dictionary<string, IReadOnlyList<object>> ToWire(IEnumerable<OfferedHandler> handlers) =>
        handlers
            .GroupBy(h => h.Name, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, IReadOnlyList<object> (g) => [.. g.Select(h => (object)h.Declaration.DeepClone())], StringComparer.Ordinal);

    private static OfferedHandler Vendor(string name, string id, PaymentPath path, string instrumentType, string schema)
    {
        var url = UcpProtocol.VendorSchemaUrl(schema);
        return new OfferedHandler(name, id, path, instrumentType, new JsonObject
        {
            ["id"] = id,
            ["version"] = UcpProtocol.Version,
            ["spec"] = url,
            ["schema"] = url,
            ["available_instruments"] = new JsonArray(new JsonObject { ["type"] = instrumentType }),
        });
    }
}
