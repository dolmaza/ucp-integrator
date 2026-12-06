using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Monitoring;

public static class MonitoringErrors
{
    public static readonly Error InvalidWindow = Error.Validation("Monitoring.InvalidWindow", "Window is one of 1h, 24h, 7d.");

    public static readonly Error InvalidFilter = Error.Validation(
        "Audit.InvalidFilter", "Outcome is one of success, refused, rejected, failed; transport is rest or mcp; from must be before to.");

    public static readonly Error InvalidCursor = Error.Validation("Audit.InvalidCursor", "The cursor is not one this API gave out.");

    public static readonly Error EntryNotFound = Error.NotFound("Audit.NotFound", "There is no such audit entry; it may have outlived the retention period.");

    public static readonly Error NotRevealable = Error.Conflict("Audit.NotRevealable", "This entry kept no sealed payload to reveal.");
}
