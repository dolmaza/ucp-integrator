using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Application.Abstractions.Commerce;

/// <summary>The error codes ports fail with when the platform answered with a mapped error.</summary>
public static class PlatformErrorCodes
{
    public static string For(CanonicalErrorCode code) => $"Platform.{code}";

    public static bool Is(this BuildingBlocks.Results.Error error, CanonicalErrorCode code) =>
        string.Equals(error.Code, For(code), StringComparison.Ordinal);
}
