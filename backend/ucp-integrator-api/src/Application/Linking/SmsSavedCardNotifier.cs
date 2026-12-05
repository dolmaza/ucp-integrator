using Microsoft.Extensions.Logging;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Abstractions.Linking;
using UcpIntegrator.Application.Abstractions.Sms;
using UcpIntegrator.Application.Payments;
using UcpIntegrator.Domain.Linking;
using UcpIntegrator.Domain.Store;

namespace UcpIntegrator.Application.Linking;

/// <summary>
/// Texts the buyer after each saved-card charge made without them (ADR-0006), at the phone they proved when linking.
/// A text that fails is logged: the charge has happened and stands.
/// </summary>
internal sealed partial class SmsSavedCardNotifier(
    IdentityLinkingSettingsProvider settings,
    IIdentityLinkRepository links,
    IStoreSettingsRepository storeSettings,
    ILinkingProtector protector,
    ISmsSender sms,
    ILogger<SmsSavedCardNotifier> logger) : ISavedCardNotifier
{
    public async Task NotifyChargedAsync(LinkedIdentity buyer, string orderRef, Money amount, CancellationToken cancellationToken)
    {
        LogCharged(logger, buyer.Id, orderRef, amount.AmountMinor, amount.Currency);
        var current = await settings.CurrentAsync(cancellationToken);
        if (!current.NotifySavedCardCharges || current.SmsSender is not { } sender || !Guid.TryParse(buyer.Id, out var id)
            || await links.GetAsync(new IdentityLinkId(id), cancellationToken) is not { } link
            || protector.OpenProfile(link.SealedProfile) is not { } profile)
        {
            return;
        }

        var store = (await storeSettings.GetAsync(cancellationToken))?.Profile ?? StoreProfile.Default;
        var text = SmsTexts.SavedCardCharged(link.Locale, store.Name, SmsTexts.Amount(amount.AmountMinor, amount.Currency), orderRef);
        var sent = await sms.SendAsync(new SmsMessage(profile.Phone, sender, text, "saved_card"), cancellationToken);
        if (sent.IsFailure)
        {
            LogNotSent(logger, buyer.Id, sent.Error.Code);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Saved card charged for linked identity {IdentityId}: order {OrderRef}, {AmountMinor} {Currency}")]
    private static partial void LogCharged(ILogger logger, string identityId, string orderRef, long amountMinor, string currency);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The saved-card charge SMS to linked identity {IdentityId} was not sent: {Code}")]
    private static partial void LogNotSent(ILogger logger, string identityId, string code);
}
