using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Auth;

public static class AuthErrors
{
    public static readonly Error InvalidCredentials =
        Error.Unauthorized("Auth.InvalidCredentials", "The email or password is incorrect.");

    /// <summary>The password was right; the account also needs its authenticator code.</summary>
    public static readonly Error SecondFactorRequired =
        Error.Unauthorized("Auth.SecondFactorRequired", "Enter the code from your authenticator app.");

    public static readonly Error InvalidSecondFactor =
        Error.Unauthorized("Auth.InvalidSecondFactor", "That code is not right. Enter the current code from your authenticator app, or a recovery code.");

    public static readonly Error InvalidSetupCode =
        Error.Validation("Auth.InvalidSetupCode", "That code is not right. Enter the current code from your authenticator app.");

    public static readonly Error SecondFactorAlreadyOn =
        Error.Conflict("Auth.SecondFactorAlreadyOn", "Two-step sign-in is already on. Turn it off first to set it up again.");

    public static readonly Error SecondFactorNotSetUp =
        Error.Conflict("Auth.SecondFactorNotSetUp", "Start the set-up first.");

    public static readonly Error InvalidRefreshToken =
        Error.Unauthorized("Auth.InvalidRefreshToken", "The session has expired. Sign in again.");

    public static readonly Error NotAuthenticated =
        Error.Unauthorized("Auth.NotAuthenticated", "Authentication is required.");

    public static readonly Error IncorrectCurrentPassword =
        Error.Validation("Auth.IncorrectCurrentPassword", "The current password is incorrect.");
}
