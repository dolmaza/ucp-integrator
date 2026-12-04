using UcpIntegrator.Application.Abstractions.Identity;

namespace UcpIntegrator.Api.Endpoints.Auth;

/// <summary>
/// The refresh token lives in an HttpOnly cookie scoped to the auth routes, out of reach of page scripts.
/// SameSite=Strict keeps cross-site requests from carrying it.
/// </summary>
internal static class RefreshTokenCookie
{
    public const string Name = "__Secure-ucp_admin_rt";
    public const string Path = AuthEndpoints.RoutePrefix;

    public static string? Read(HttpRequest request) => request.Cookies[Name];

    public static void Write(HttpResponse response, IssuedToken token) =>
        response.Cookies.Append(Name, token.Value, Options(token.ExpiresAt));

    public static void Clear(HttpResponse response) => response.Cookies.Delete(Name, Options(expires: null));

    private static CookieOptions Options(DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = Path,
        Expires = expires,
        IsEssential = true,
    };
}
