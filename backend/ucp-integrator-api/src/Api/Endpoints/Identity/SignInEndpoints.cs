using System.Security.Cryptography;
using UcpIntegrator.Api.Authorization;
using UcpIntegrator.Api.Linking;
using UcpIntegrator.Application.Linking;
using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Api.Endpoints.Identity;

/// <summary>
/// <c>GET /oauth/authorize</c> and the hosted sign-in pages it leads to (ADR-0015). A sign-in belongs to the browser
/// that started it: a random cookie, sent only to <c>/oauth</c> and only on same-site requests, whose hash the
/// sign-in stores. A form posted from another site arrives without it and finds no sign-in, which is also the CSRF
/// defence.
/// </summary>
internal sealed class SignInEndpoints : IEndpointGroup
{
    public const string BindingCookie = "ucp_signin";

    private const string AssetPrefix = "SignInAssets.";

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet(OAuthIssuer.AuthorizePath, async (HttpContext context, HostedSignIn signIn, OAuthIssuer issuer) =>
            {
                var q = context.Request.Query;
                var parameters = new AuthorizeParameters(
                    One(q, "response_type"), One(q, "client_id"), One(q, "redirect_uri"), One(q, "scope"), One(q, "state"), One(q, "code_challenge"),
                    One(q, "code_challenge_method"), One(q, "ui_locales"));
                var binding = Bind(context);
                var outcome = await signIn.StartAsync(parameters, binding, issuer.For(OAuthEndpoints.Origin(context)), context.RequestAborted);
                return outcome switch
                {
                    AuthorizeOutcome.Started started => Results.Redirect($"{OAuthIssuer.LoginPath}/{started.Id}", permanent: false, preserveMethod: false),
                    AuthorizeOutcome.RedirectTo redirect => SeeOther(redirect.Url),
                    AuthorizeOutcome.ShowError error => Page(
                        context, SignInPage.RenderError(error.Problem, SignInLocales.Pick(One(q, "ui_locales"))), StatusCodes.Status400BadRequest),
                    _ => Results.StatusCode(StatusCodes.Status500InternalServerError),
                };
            })
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.OAuth)
            .ExcludeFromDescription();

        var login = app.MapGroup(OAuthIssuer.LoginPath).AllowAnonymous().ExcludeFromDescription();

        login.MapGet("/{id}", async (string id, string? lang, HttpContext context, HostedSignIn signIn) =>
            {
                if (!TryId(id, out var requestId) || Binding(context) is not { } binding ||
                    await signIn.ViewAsync(requestId, binding, lang, context.RequestAborted) is not { } view)
                {
                    return Lost(context, lang);
                }

                return Page(context, view);
            });

        login.MapPost("/{id}/phone", (string id, HttpContext context, HostedSignIn signIn) =>
                StepAsync(id, context, (requestId, binding, form) => signIn.SendCodeAsync(requestId, binding, One(form, "phone"), context.RequestAborted)))
            .RequireRateLimiting(RateLimitPolicies.CodeSend)
            .DisableAntiforgery();

        login.MapPost("/{id}/resend", (string id, HttpContext context, HostedSignIn signIn) =>
                StepAsync(id, context, (requestId, binding, _) => signIn.SendCodeAsync(requestId, binding, phoneInput: null, context.RequestAborted)))
            .RequireRateLimiting(RateLimitPolicies.CodeSend)
            .DisableAntiforgery();

        login.MapPost("/{id}/code", (string id, HttpContext context, HostedSignIn signIn) =>
                StepAsync(id, context, (requestId, binding, form) => signIn.VerifyCodeAsync(requestId, binding, One(form, "code"), context.RequestAborted)))
            .RequireRateLimiting(RateLimitPolicies.OAuth)
            .DisableAntiforgery();

        login.MapPost("/{id}/email-code", (string id, HttpContext context, HostedSignIn signIn) =>
                StepAsync(id, context, (requestId, binding, form) => signIn.VerifyEmailCodeAsync(requestId, binding, One(form, "code"), context.RequestAborted)))
            .RequireRateLimiting(RateLimitPolicies.OAuth)
            .DisableAntiforgery();

        login.MapPost("/{id}/email-resend", (string id, HttpContext context, HostedSignIn signIn) =>
                StepAsync(id, context, (requestId, binding, _) => signIn.ResendEmailCodeAsync(requestId, binding, context.RequestAborted)))
            .RequireRateLimiting(RateLimitPolicies.CodeSend)
            .DisableAntiforgery();

        login.MapPost("/{id}/change-phone", (string id, HttpContext context, HostedSignIn signIn) =>
                StepAsync(id, context, (requestId, binding, _) => signIn.ChangePhoneAsync(requestId, binding, context.RequestAborted)))
            .RequireRateLimiting(RateLimitPolicies.OAuth)
            .DisableAntiforgery();

        login.MapPost("/{id}/consent", async (string id, HttpContext context, HostedSignIn signIn, OAuthIssuer issuer) =>
            {
                if (!TryId(id, out var requestId) || Binding(context) is not { } binding || !context.Request.HasFormContentType)
                {
                    return Lost(context, null);
                }

                var form = await context.Request.ReadFormAsync(context.RequestAborted);
                var decision = One(form, "decision");
                if (decision is not ("allow" or "deny"))
                {
                    return Results.Redirect($"{OAuthIssuer.LoginPath}/{requestId}");
                }

                var result = await signIn.DecideAsync(
                    requestId, binding, decision == "allow", issuer.For(OAuthEndpoints.Origin(context)), context.RequestAborted);
                if (result.IsSuccess)
                {
                    return SeeOther(result.Value);
                }

                return await signIn.ViewAsync(requestId, binding, null, context.RequestAborted) is { } view ? Page(context, view) : Lost(context, null);
            })
            .RequireRateLimiting(RateLimitPolicies.OAuth)
            .DisableAntiforgery();

        app.MapGet("/oauth/assets/{name}", (string name, HttpContext context) =>
            {
                var stream = typeof(SignInEndpoints).Assembly.GetManifestResourceStream(AssetPrefix + name);
                if (stream is null)
                {
                    return Results.NotFound();
                }

                context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
                var type = Path.GetExtension(name) switch
                {
                    ".css" => "text/css; charset=utf-8",
                    ".js" => "text/javascript; charset=utf-8",
                    ".woff2" => "font/woff2",
                    _ => "application/octet-stream",
                };
                return Results.Stream(stream, type);
            })
            .AllowAnonymous()
            .ExcludeFromDescription();
    }

    /// <summary>Runs one step. A step that moved on redirects to the page (so a reload does not post again); a problem is shown at once.</summary>
    private static async Task<IResult> StepAsync(
        string id, HttpContext context, Func<AuthorizationRequestId, string, IFormCollection, Task<SignInView?>> step)
    {
        if (!TryId(id, out var requestId) || Binding(context) is not { } binding)
        {
            return Lost(context, null);
        }

        var form = context.Request.HasFormContentType ? await context.Request.ReadFormAsync(context.RequestAborted) : FormCollection.Empty;
        var view = await step(requestId, binding, form);
        if (view is null)
        {
            return Lost(context, null);
        }

        return view.Problem is null ? SeeOther($"{OAuthIssuer.LoginPath}/{requestId}") : Page(context, view);
    }

    private static IResult Page(HttpContext context, SignInView view)
    {
        string? target = null;
        if (view.Step == SignInStep.Consent && Uri.TryCreate(view.RedirectUri, UriKind.Absolute, out var redirect))
        {
            target = redirect.Scheme is "https" or "http" ? redirect.GetLeftPart(UriPartial.Authority) : redirect.Scheme + ":";
        }

        return Page(context, SignInPage.Render(view, OAuthIssuer.LoginPath), StatusCodes.Status200OK, target);
    }

    private static IResult Page(HttpContext context, string html, int status, string? formTarget = null)
    {
        var headers = context.Response.Headers;
        headers.CacheControl = "no-store";
        headers.ContentSecurityPolicy =
            "default-src 'none'; style-src 'self'; font-src 'self'; script-src 'self'; img-src 'self'; " +
            $"form-action 'self'{(formTarget is null ? string.Empty : " " + formTarget)}; frame-ancestors 'none'; base-uri 'none'";
        return Results.Content(html, "text/html; charset=utf-8", statusCode: status);
    }

    private static IResult Lost(HttpContext context, string? lang) =>
        Page(context, SignInPage.RenderError(SignInProblem.Ended, SignInLocales.Normalize(lang) ?? SignInLocales.Pick(context.Request.Headers.AcceptLanguage)),
            StatusCodes.Status404NotFound);

    private static SeeOtherResult SeeOther(string url) => new SeeOtherResult(url);

    private static bool TryId(string value, out AuthorizationRequestId id)
    {
        var ok = Guid.TryParseExact(value, "N", out var guid);
        id = new AuthorizationRequestId(guid);
        return ok;
    }

    /// <summary>The hash of this browser's sign-in cookie, setting a new one when it has none.</summary>
    private static string Bind(HttpContext context)
    {
        if (Binding(context) is { } existing)
        {
            return existing;
        }

        var value = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        context.Response.Cookies.Append(BindingCookie, value, new CookieOptions
        {
            HttpOnly = true,
            Secure = context.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Path = "/oauth",
            MaxAge = AuthorizationRequest.Lifetime + TimeSpan.FromMinutes(5),
            IsEssential = true,
        });
        return LinkingCrypto.Sha256Hex(value);
    }

    private static string? Binding(HttpContext context) =>
        context.Request.Cookies.TryGetValue(BindingCookie, out var value) && value is { Length: 43 } ? LinkingCrypto.Sha256Hex(value) : null;

    private static string? One(IQueryCollection query, string name) => query.TryGetValue(name, out var v) && v.Count == 1 ? v[0] : null;

    private static string? One(IFormCollection form, string name) => form.TryGetValue(name, out var v) && v.Count == 1 ? v[0] : null;

    /// <summary>303, so the browser follows a form post with a GET.</summary>
    private sealed class SeeOtherResult(string url) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.StatusCode = StatusCodes.Status303SeeOther;
            httpContext.Response.Headers.Location = url;
            httpContext.Response.Headers.CacheControl = "no-store";
            return Task.CompletedTask;
        }
    }
}
