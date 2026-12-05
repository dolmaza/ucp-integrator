using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Api.Ucp;

/// <summary>Protocol-level refusals: an HTTP status with a <c>{code, content}</c> body (overview, Error Handling).</summary>
internal static class UcpProtocolErrors
{
    public static UcpHttpResponse From(Error error)
    {
        var (status, code) = error.Code switch
        {
            UcpErrorCodes.InvalidProfileUrl or UcpErrorCodes.InvalidRequest or UcpErrorCodes.RequestTooLarge
                or UcpErrorCodes.DigestMismatch or UcpErrorCodes.AlgorithmUnsupported
                => (StatusCodes.Status400BadRequest, error.Code),
            UcpErrorCodes.SignatureMissing or UcpErrorCodes.SignatureInvalid or UcpErrorCodes.KeyNotFound or UcpErrorCodes.ApiKeyInvalid
                => (StatusCodes.Status401Unauthorized, error.Code),
            UcpErrorCodes.ProfileNotTrusted => (StatusCodes.Status403Forbidden, error.Code),
            UcpErrorCodes.RateLimited => (StatusCodes.Status429TooManyRequests, error.Code),
            UcpErrorCodes.ProfileUnreachable => (StatusCodes.Status424FailedDependency, error.Code),
            UcpErrorCodes.ProfileMalformed or UcpErrorCodes.VersionUnsupported => (StatusCodes.Status422UnprocessableEntity, error.Code),
            UcpErrorCodes.NotFound => (StatusCodes.Status404NotFound, error.Code),
            UcpErrorCodes.IdempotencyConflict or UcpErrorCodes.RequestInProgress => (StatusCodes.Status409Conflict, error.Code),
            UcpErrorCodes.ServiceUnavailable => (StatusCodes.Status503ServiceUnavailable, error.Code),
            _ => error.Type switch
            {
                ErrorType.Validation => (StatusCodes.Status400BadRequest, UcpErrorCodes.InvalidRequest),
                ErrorType.NotFound => (StatusCodes.Status404NotFound, UcpErrorCodes.NotFound),
                ErrorType.Conflict => (StatusCodes.Status409Conflict, "conflict"),
                _ => (StatusCodes.Status500InternalServerError, "internal_error"),
            },
        };

        var content = status == StatusCodes.Status500InternalServerError ? "An unexpected error occurred." : error.Message;
        return UcpHttpResponse.Json(status, new UcpProtocolError(code, content));
    }

    public static UcpHttpResponse Of(int status, string code, string content) =>
        UcpHttpResponse.Json(status, new UcpProtocolError(code, content));
}
