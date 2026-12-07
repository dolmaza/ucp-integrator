using Microsoft.Extensions.Logging;
using UcpIntegrator.Application.Abstractions.Email;
using UcpIntegrator.Domain.Store;

namespace UcpIntegrator.Application.Linking;

/// <summary>
/// Tells the account's owner by email that an assistant was linked to it (ADR-0008), so a linking they did not make
/// does not go unnoticed. Best effort: the link stands whether or not the email leaves.
/// </summary>
public sealed partial class LinkEmailNotifier(
    IdentityLinkingReadiness readiness, IStoreSettingsRepository storeSettings, IEmailSender email, ILogger<LinkEmailNotifier> logger)
{
    /// <summary>Never throws: by now the link and its tokens are saved, and the platform must get them.</summary>
    public async Task LinkedAsync(string? to, string locale, string agentName, CancellationToken cancellationToken)
    {
        try
        {
            await SendAsync(to, locale, agentName, cancellationToken);
        }
#pragma warning disable CA1031 // Best effort by design: whatever went wrong, the token exchange goes on.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogFailed(logger, exception);
        }
    }

    private async Task SendAsync(string? to, string locale, string agentName, CancellationToken cancellationToken)
    {
        var from = (await readiness.StatusAsync(cancellationToken)).Settings.EmailSender;
        if (string.IsNullOrWhiteSpace(to) || from is null)
        {
            return;
        }

        var store = (await storeSettings.GetAsync(cancellationToken))?.Profile ?? StoreProfile.Default;
        var (subject, text) = EmailTexts.Linked(locale, store.Name, agentName);
        var sent = await email.SendAsync(new EmailMessage(to, from, store.Name, subject, text, "link_notice"), cancellationToken);
        if (sent.IsFailure)
        {
            LogNotSent(logger, sent.Error.Code);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The notice of a new identity link failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The notice of a new identity link could not be emailed: {Code}")]
    private static partial void LogNotSent(ILogger logger, string code);
}
