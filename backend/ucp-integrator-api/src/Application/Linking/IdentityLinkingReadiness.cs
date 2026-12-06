using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Email;
using UcpIntegrator.Application.Abstractions.Sms;
using UcpIntegrator.Domain.Connectors.Operations;
using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Application.Linking;

/// <summary>
/// Whether identity linking is live: switched on, an SMS sender, an email sender and their credential in place, and
/// a published connector that can find customers by phone. Only then is it advertised and are shopper sign-ins and tokens honoured.
/// </summary>
public sealed class IdentityLinkingReadiness(IdentityLinkingSettingsProvider settings, IActiveConnector connector, ISmsSender sms, IEmailSender email)
{
    private LinkingStatus? _status;

    public async Task<LinkingStatus> StatusAsync(CancellationToken cancellationToken)
    {
        if (_status is not null)
        {
            return _status;
        }

        return _status = await ForAsync(await settings.CurrentAsync(cancellationToken), cancellationToken);
    }

    /// <summary>The status <paramref name="candidate"/> settings would have, e.g. just after saving them.</summary>
    public async Task<LinkingStatus> ForAsync(IdentityLinkingSettings candidate, CancellationToken cancellationToken)
    {
        var ports = await connector.GetAsync(cancellationToken);
        var smsReady = await sms.IsReadyAsync(cancellationToken);
        return new LinkingStatus(
            candidate, smsReady, ports?.Customer is not null, ports?.Manifest.Supports(OperationKeys.CustomerGetAddresses) == true,
            ports?.Manifest.Supports(OperationKeys.CustomerListSavedPaymentTokens) == true, await email.IsReadyAsync(cancellationToken));
    }
}

/// <param name="SmsReady">The SMS provider has its credential.</param>
/// <param name="ConnectorReady">The published connector maps <c>customer.findByPhone</c>.</param>
/// <param name="SavedAddresses">It also maps <c>customer.getAddresses</c>, so linked buyers are offered their addresses.</param>
/// <param name="SavedCards">It also maps <c>customer.listSavedPaymentTokens</c> (saved-card path, ADR-0006).</param>
/// <param name="EmailReady">The email provider has its credential.</param>
public sealed record LinkingStatus(
    IdentityLinkingSettings Settings, bool SmsReady, bool ConnectorReady, bool SavedAddresses = false, bool SavedCards = false, bool EmailReady = false)
{
    public bool Active =>
        Settings.Enabled && Settings.SmsSender is not null && Settings.EmailSender is not null && SmsReady && EmailReady && ConnectorReady;
}
