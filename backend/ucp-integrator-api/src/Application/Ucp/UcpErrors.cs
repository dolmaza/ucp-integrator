using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Ucp;

/// <summary>
/// Protocol-level refusals: the transport answers them with a 4xx/5xx status and a <c>{code, content}</c> body.
/// Business outcomes are not errors; they come back as a successful <see cref="UcpOutcome{T}"/> refusal.
/// </summary>
public static class UcpErrors
{
    public static Error InvalidProfileUrl(string detail) => Error.Validation(UcpErrorCodes.InvalidProfileUrl, detail);

    public static Error ProfileUnreachable(string detail) => Error.Failure(UcpErrorCodes.ProfileUnreachable, detail);

    public static Error ProfileMalformed(string detail) => Error.Failure(UcpErrorCodes.ProfileMalformed, detail);

    public static Error VersionUnsupported(string version) => Error.Failure(
        UcpErrorCodes.VersionUnsupported,
        $"Protocol version {version} is not supported. This business supports version {UcpProtocol.Version}.");

    public static Error InvalidRequest(string detail) => Error.Validation(UcpErrorCodes.InvalidRequest, detail);

    public static Error RequestTooLarge(string detail) => Error.Validation(UcpErrorCodes.RequestTooLarge, detail);

    public static readonly Error ServiceUnavailable =
        Error.Failure(UcpErrorCodes.ServiceUnavailable, "The store is temporarily unavailable. Retry later.");

    public static Error NotFound(string what) => Error.NotFound(UcpErrorCodes.NotFound, $"{what} does not exist.");
}
