namespace UcpIntegrator.Api.Ucp;

internal static partial class UcpResponseLog
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "A UCP response went out unsigned: {Detail}")]
    public static partial void Unsigned(ILogger logger, string detail);
}
