using System.Net.Http.Headers;
using System.Text;
using UcpIntegrator.Api.Authorization;
using UcpIntegrator.Application.Linking;
using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Api.Endpoints.Identity;

/// <summary>
/// The OAuth 2.0 authorization server for identity linking (UCP <c>dev.ucp.common.identity_linking</c>, ADR-0015):
/// RFC 8414 and RFC 9728 metadata, the token endpoint and RFC 7009 revocation. The authorize endpoint and the hosted
/// sign-in pages are in <see cref="SignInEndpoints"/>.
/// </summary>
internal sealed class OAuthEndpoints : IEndpointGroup
{
    public const string AuthorizationServerMetadataPath = "/.well-known/oauth-authorization-server";
    public const string ProtectedResourceMetadataPath = "/.well-known/oauth-protected-resource";

    private static readonly string[] ClientAuthMethods = ["none", "client_secret_basic", "client_secret_post"];
    private static readonly string[] ResponseTypes = ["code"];
    private static readonly string[] ResponseModes = ["query"];
    private static readonly string[] GrantTypes = ["authorization_code", "refresh_token"];
    private static readonly string[] ChallengeMethods = ["S256"];
    private static readonly string[] BearerMethods = ["header"];

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet(AuthorizationServerMetadataPath, async (HttpContext context, IdentityLinkingReadiness readiness, OAuthIssuer issuer) =>
            {
                if (!(await readiness.StatusAsync(context.RequestAborted)).Active)
                {
                    return Results.NotFound();
                }

                var iss = issuer.For(Origin(context));
                context.Response.Headers.CacheControl = "public, max-age=300";
                return Results.Json(new Dictionary<string, object>
                {
                    ["issuer"] = iss,
                    ["authorization_endpoint"] = iss + OAuthIssuer.AuthorizePath,
                    ["token_endpoint"] = iss + OAuthIssuer.TokenPath,
                    ["revocation_endpoint"] = iss + OAuthIssuer.RevokePath,
                    ["scopes_supported"] = LinkingScopes.Supported,
                    ["response_types_supported"] = ResponseTypes,
                    ["response_modes_supported"] = ResponseModes,
                    ["grant_types_supported"] = GrantTypes,
                    ["code_challenge_methods_supported"] = ChallengeMethods,
                    ["token_endpoint_auth_methods_supported"] = ClientAuthMethods,
                    ["revocation_endpoint_auth_methods_supported"] = ClientAuthMethods,
                    ["authorization_response_iss_parameter_supported"] = true,
                    ["ui_locales_supported"] = SignInLocales.Supported,
                });
            })
            .AllowAnonymous()
            .ExcludeFromDescription();

        app.MapGet(ProtectedResourceMetadataPath, async (HttpContext context, IdentityLinkingReadiness readiness, OAuthIssuer issuer) =>
            {
                if (!(await readiness.StatusAsync(context.RequestAborted)).Active)
                {
                    return Results.NotFound();
                }

                var iss = issuer.For(Origin(context));
                context.Response.Headers.CacheControl = "public, max-age=300";
                return Results.Json(new Dictionary<string, object>
                {
                    ["resource"] = iss,
                    ["authorization_servers"] = new[] { iss },
                    ["scopes_supported"] = LinkingScopes.Supported,
                    ["bearer_methods_supported"] = BearerMethods,
                    ["resource_name"] = "UCP Integrator",
                });
            })
            .AllowAnonymous()
            .ExcludeFromDescription();

        app.MapPost(OAuthIssuer.TokenPath, async (HttpContext context, OAuthTokenService service) =>
            {
                NoStore(context);
                if (!context.Request.HasFormContentType)
                {
                    return Error(OAuthError.InvalidRequest("Send the request as application/x-www-form-urlencoded."));
                }

                var form = await context.Request.ReadFormAsync(context.RequestAborted);
                var request = new TokenRequest(
                    One(form, "grant_type"), One(form, "code"), One(form, "redirect_uri"), One(form, "code_verifier"), One(form, "refresh_token"),
                    One(form, "scope"));
                var outcome = await service.ExchangeAsync(request, Credentials(context, form), context.RequestAborted);
                return outcome switch
                {
                    TokenOutcome.Issued issued => Results.Json(issued.Response),
                    TokenOutcome.Failed failed => Error(failed.Error),
                    _ => Results.StatusCode(StatusCodes.Status500InternalServerError),
                };
            })
            .AllowAnonymous()
            .DisableAntiforgery()
            .RequireRateLimiting(RateLimitPolicies.OAuth)
            .ExcludeFromDescription();

        app.MapPost(OAuthIssuer.RevokePath, async (HttpContext context, OAuthTokenService service) =>
            {
                NoStore(context);
                if (!context.Request.HasFormContentType)
                {
                    return Error(OAuthError.InvalidRequest("Send the request as application/x-www-form-urlencoded."));
                }

                var form = await context.Request.ReadFormAsync(context.RequestAborted);
                var error = await service.RevokeAsync(One(form, "token"), Credentials(context, form), context.RequestAborted);
                return error is null ? Results.Ok() : Error(error);
            })
            .AllowAnonymous()
            .DisableAntiforgery()
            .RequireRateLimiting(RateLimitPolicies.OAuth)
            .ExcludeFromDescription();
    }

    internal static string Origin(HttpContext context) => $"{context.Request.Scheme}://{context.Request.Host}";

    private static void NoStore(HttpContext context)
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.Pragma = "no-cache";
    }

    private static IResult Error(OAuthError error)
    {
        if (error.Status == StatusCodes.Status401Unauthorized)
        {
            return new ChallengeJson(error);
        }

        return Results.Json(error, statusCode: error.Status);
    }

    /// <summary>A parameter sent more than once is treated as missing (RFC 6749 §3.2: it must not be repeated).</summary>
    private static string? One(IFormCollection form, string name) => form.TryGetValue(name, out var values) && values.Count == 1 ? values[0] : null;

    /// <summary>
    /// The client's credentials from HTTP Basic (RFC 6749 §2.3.1: both halves form-url-encoded) or the body. Using
    /// both is an error, so a client cannot authenticate twice with different identities.
    /// </summary>
    internal static ClientCredentials Credentials(HttpContext context, IFormCollection form)
    {
        var bodyId = One(form, "client_id");
        var bodySecret = One(form, "client_secret");
        if (!AuthenticationHeaderValue.TryParse(context.Request.Headers.Authorization, out var header) ||
            !string.Equals(header.Scheme, "Basic", StringComparison.OrdinalIgnoreCase))
        {
            return new ClientCredentials(bodyId, bodySecret);
        }

        string decoded;
        try
        {
            decoded = Encoding.UTF8.GetString(Convert.FromBase64String(header.Parameter ?? string.Empty));
        }
        catch (FormatException)
        {
            return new ClientCredentials(null, null, Conflicting: true);
        }

        var colon = decoded.IndexOf(':', StringComparison.Ordinal);
        if (colon < 0)
        {
            return new ClientCredentials(null, null, Conflicting: true);
        }

        var id = Uri.UnescapeDataString(decoded[..colon].Replace('+', ' '));
        var secret = Uri.UnescapeDataString(decoded[(colon + 1)..].Replace('+', ' '));
        var conflicting = bodySecret is not null || (bodyId is not null && bodyId != id);
        return new ClientCredentials(id, secret, conflicting);
    }

    /// <summary>401 with the Basic challenge RFC 6749 §5.2 asks for when the client tried HTTP authentication.</summary>
    private sealed class ChallengeJson(OAuthError error) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            if (httpContext.Request.Headers.Authorization.Count > 0)
            {
                httpContext.Response.Headers.WWWAuthenticate = "Basic realm=\"oauth\"";
            }

            return Results.Json(error, statusCode: error.Status).ExecuteAsync(httpContext);
        }
    }
}
