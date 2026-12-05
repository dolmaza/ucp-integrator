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

    public static Error SignatureMissing(string detail) => Error.Unauthorized(UcpErrorCodes.SignatureMissing, detail);

    public static Error SignatureInvalid(string detail) => Error.Unauthorized(UcpErrorCodes.SignatureInvalid, detail);

    public static Error KeyNotFound(string keyId) =>
        Error.Unauthorized(UcpErrorCodes.KeyNotFound, $"The agent profile publishes no verification key with kid={keyId}.");

    public static readonly Error DigestMismatch =
        Error.Validation(UcpErrorCodes.DigestMismatch, "The Content-Digest does not match the request body (sha-256 over the raw bytes).");

    public static Error AlgorithmUnsupported(string keyId) =>
        Error.Validation(UcpErrorCodes.AlgorithmUnsupported, $"The key kid={keyId} uses an algorithm this business cannot verify (ES256, ES384 or EdDSA).");

    public static Error ProfileNotTrusted(string detail) => Error.Failure(UcpErrorCodes.ProfileNotTrusted, detail);

    public static readonly Error ApiKeyInvalid =
        Error.Unauthorized(UcpErrorCodes.ApiKeyInvalid, "The API key is unknown, revoked, or was not issued to the agent named in UCP-Agent.");

    public static Error NotFound(string what) => Error.NotFound(UcpErrorCodes.NotFound, $"{what} does not exist.");
}
