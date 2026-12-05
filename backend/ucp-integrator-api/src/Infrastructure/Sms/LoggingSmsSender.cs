using Microsoft.Extensions.Logging;
using UcpIntegrator.Application.Abstractions.Sms;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Infrastructure.Sms;

/// <summary>Development only (<c>Sms:Provider=Log</c>): writes each text to the log, so sign-in can be tried without an SMS account.</summary>
internal sealed partial class LoggingSmsSender(ILogger<LoggingSmsSender> logger) : ISmsSender
{
    public Task<bool> IsReadyAsync(CancellationToken cancellationToken) => Task.FromResult(true);

    public Task<Result<SmsReceipt>> SendAsync(SmsMessage message, CancellationToken cancellationToken)
    {
        LogText(logger, message.To, message.Sender, message.Text);
        return Task.FromResult<Result<SmsReceipt>>(new SmsReceipt("log-" + Guid.NewGuid().ToString("N")));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "DEVELOPMENT SMS to {To} from {Sender}: {Text}")]
    private static partial void LogText(ILogger logger, string to, string sender, string text);
}
