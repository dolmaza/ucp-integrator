using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Ucp;

namespace UcpIntegrator.Application.Linking;

/// <summary>
/// The authorization server's issuer: the gateway's public origin, with no trailing slash. Agents compare it byte for
/// byte with the metadata's <c>issuer</c> and the <c>iss</c> of every authorization response, so it never varies.
/// </summary>
public sealed class OAuthIssuer(IOptions<UcpOptions> options)
{
    public const string AuthorizePath = "/oauth/authorize";
    public const string TokenPath = "/oauth/token";
    public const string RevokePath = "/oauth/revoke";
    public const string LoginPath = "/oauth/login";

    /// <param name="requestOrigin">Used only when no public base URL is configured (development).</param>
    public string For(string requestOrigin) =>
        (string.IsNullOrWhiteSpace(options.Value.PublicBaseUrl) ? requestOrigin : options.Value.PublicBaseUrl).TrimEnd('/');
}
