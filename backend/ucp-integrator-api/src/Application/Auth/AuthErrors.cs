using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Auth;

public static class AuthErrors
{
    public static readonly Error InvalidCredentials =
        Error.Unauthorized("Auth.InvalidCredentials", "The email or password is incorrect.");

    public static readonly Error InvalidRefreshToken =
        Error.Unauthorized("Auth.InvalidRefreshToken", "The session has expired. Sign in again.");

    public static readonly Error NotAuthenticated =
        Error.Unauthorized("Auth.NotAuthenticated", "Authentication is required.");

    public static readonly Error IncorrectCurrentPassword =
        Error.Validation("Auth.IncorrectCurrentPassword", "The current password is incorrect.");
}
