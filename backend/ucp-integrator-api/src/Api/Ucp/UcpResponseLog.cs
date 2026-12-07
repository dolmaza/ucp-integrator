namespace UcpIntegrator.Api.Ucp;

internal static partial class UcpResponseLog
{
    [LoggerMessage(Level = LogLevel.Error, Message = "A UCP response went out unsigned ({Reason}): {Detail}")]
    public static partial void Unsigned(ILogger logger, string reason, string detail);
}
