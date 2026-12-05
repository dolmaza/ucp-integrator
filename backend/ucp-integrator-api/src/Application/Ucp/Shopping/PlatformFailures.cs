using Microsoft.Extensions.Logging;
using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Application.Ucp.Shopping;

/// <summary>
/// Splits platform failures into refusals of the agent's input, which become UCP messages, and faults of the
/// store or the connector, which the agent can only retry later (503). Platform wording never reaches agents.
/// </summary>
public static partial class PlatformFailures
{
    public static bool IsRefusal(Error error) =>
        error.Is(CanonicalErrorCode.OutOfStock) || error.Is(CanonicalErrorCode.NotFound) || error.Is(CanonicalErrorCode.InvalidInput)
        || error.Is(CanonicalErrorCode.DiscountInvalid) || error.Is(CanonicalErrorCode.Conflict);

    public static Error Unavailable(ILogger logger, string operation, Error error)
    {
        LogFault(logger, operation, error.Code, error.Message);
        return UcpErrors.ServiceUnavailable;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The platform failed {Operation}: {Code} {Detail}")]
    private static partial void LogFault(ILogger logger, string operation, string code, string detail);
}
