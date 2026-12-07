using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Payments.Dtos;
using UcpIntegrator.Application.Store;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Domain.Payments;

namespace UcpIntegrator.Application.Payments;

/// <summary>Renders payment settings with what the published connector carries and what agents are offered.</summary>
internal sealed class PaymentSettingsView(IActiveConnector connector, StoreSettingsProvider store)
{
    public async Task<PaymentSettingsDto> RenderAsync(PaymentSettings settings, bool saved, CancellationToken cancellationToken)
    {
        var manifest = (await connector.GetAsync(cancellationToken))?.Manifest;
        var offered = PaymentHandlers.Offered(manifest, settings);
        var currency = (await store.CurrentAsync(cancellationToken)).Profile.Currency;
        var paths = Enum.GetValues<PaymentPath>().Select(path =>
        {
            var handler = offered.FirstOrDefault(h => h.Path == path);
            return new PaymentPathDto(
                path, Enabled(settings, path), manifest?.PaymentPaths.Contains(path) == true, handler is not null, handler?.Name, handler?.Id,
                settings.RequiresMandate(path));
        });

        Guid? acceptedBy = Guid.TryParse(settings.LiabilityAcceptedBy, out var id) ? id : null;
        return new PaymentSettingsDto(
            [.. paths],
            WalletHandlerDto.From(settings.Wallet),
            new SavedCardPolicyDto(
                settings.SavedCardEnabled, settings.SavedCardMaxPerOrderMinor, settings.SavedCardMaxPerDayMinor, settings.SavedCardCategories,
                settings.LiabilityAcceptedAt, acceptedBy),
            currency,
            saved ? settings.Revision : 0,
            saved ? settings.UpdatedAt : null);
    }

    private static bool Enabled(PaymentSettings settings, PaymentPath path) => path switch
    {
        PaymentPath.HostedPage => settings.HostedPageEnabled,
        PaymentPath.CashOnDelivery => settings.CashOnDeliveryEnabled,
        PaymentPath.WalletToken => settings.WalletEnabled,
        PaymentPath.SavedToken => settings.SavedCardEnabled,
        _ => false,
    };
}
