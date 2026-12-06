using Microsoft.Extensions.Logging;
using UcpIntegrator.Application.Abstractions.Email;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Infrastructure.Email;

/// <summary>Development only (<c>Sms:Provider=Log</c>): writes each email to the log, so sign-in can be tried without a provider account.</summary>
internal sealed partial class LoggingEmailSender(ILogger<LoggingEmailSender> logger) : IEmailSender
{
    public Task<bool> IsReadyAsync(CancellationToken cancellationToken) => Task.FromResult(true);

    public Task<Result<EmailReceipt>> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        LogEmail(logger, message.To, message.From, message.Subject, message.Text);
        return Task.FromResult<Result<EmailReceipt>>(new EmailReceipt("log-" + Guid.NewGuid().ToString("N")));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "DEVELOPMENT EMAIL to {To} from {From}: {Subject}\n{Text}")]
    private static partial void LogEmail(ILogger logger, string to, string from, string subject, string text);
}
