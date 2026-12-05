using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Sms;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Linking;
using UcpIntegrator.Domain.Store;

namespace UcpIntegrator.Application.Linking.Commands.SendTestSms;

/// <summary>Texts a test message with the saved sender, so an Admin can check delivery to Georgian numbers before turning linking on.</summary>
internal sealed class SendTestSmsCommandHandler(IdentityLinkingSettingsProvider settings, IStoreSettingsRepository storeSettings, ISmsSender sms)
    : ICommandHandler<SendTestSmsCommand, SmsReceipt>
{
    public async Task<Result<SmsReceipt>> HandleAsync(SendTestSmsCommand command, CancellationToken cancellationToken)
    {
        if (PhoneNumbers.Normalize(command.Phone) is not { } phone)
        {
            return LinkingFlowErrors.PhoneInvalid;
        }

        if ((await settings.CurrentAsync(cancellationToken)).SmsSender is not { } sender)
        {
            return IdentityLinkingErrors.SenderRequired;
        }

        var store = (await storeSettings.GetAsync(cancellationToken))?.Profile ?? StoreProfile.Default;
        return await sms.SendAsync(new SmsMessage(phone, sender, SmsTexts.Test(SignInLocales.Normalize(command.Locale) ?? SignInLocales.English, store.Name), "test"), cancellationToken);
    }
}
