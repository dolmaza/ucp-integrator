using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Outbound;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Requests;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Templating;

namespace UcpIntegrator.Infrastructure.Connectors.Declarative.Auth;

/// <summary>Adds the platform credentials to a request, reading them from the vault at call time.</summary>
internal sealed class RequestAuthenticator(
    IKeyVault vault, OAuth2TokenCache oauth, ScribanSandbox templates, IOptions<OutboundOptions> outbound, TimeProvider clock)
{
    public const string MissingSecretCode = "Auth.SecretMissing";
    public const string UnknownSchemeCode = "Auth.UnknownScheme";
    public const string SecretNotBoundCode = "Auth.SecretNotBound";
    public const string InsecureDestinationCode = "Auth.InsecureDestination";

    private static Result Insecure(string? secretRef, Uri? destination) => Result.Failure(Error.Validation(
        InsecureDestinationCode,
        $"The secret '{secretRef}' is sent only over https, and {destination?.GetLeftPart(UriPartial.Authority) ?? "this URL"} is not."));

    /// <summary>
    /// A secret travels encrypted. Plain http is for the development stack only, where the shop sits on the compose
    /// network (the switch that lets connectors reach it cannot be set outside Development).
    /// </summary>
    private bool Protects(Uri destination) =>
        destination.Scheme == Uri.UriSchemeHttps || (outbound.Value.AllowPrivateNetworks && destination.Scheme == Uri.UriSchemeHttp);

    private static Result NotBound(string? secretRef, Uri? destination) => Result.Failure(Error.Validation(
        SecretNotBoundCode,
        $"The secret '{secretRef}' may not be sent to {destination?.Authority ?? "this URL"}. An admin lists the hosts a secret may go to under credentials."));

    public async Task<Result> ApplyAsync(
        HttpRequestMessage request, PreparedRequest prepared, ConnectorDefinition definition, SecretRedactor redactor, CancellationToken cancellationToken)
    {
        var auth = definition.Auth;
        if (auth.Scheme == AuthScheme.None)
        {
            return Result.Success();
        }

        if (await vault.GetConnectorSecretAsync(auth.SecretRef ?? string.Empty, cancellationToken) is not { } bound)
        {
            return Result.Failure(Error.Validation(MissingSecretCode, $"The vault has no secret named '{auth.SecretRef}'. Add it under credentials."));
        }

        // The base URL and the secret's name both come from the connector, so the secret itself says where it may go:
        // otherwise a draft pointed at another server would be handed any secret in the vault (or its signature).
        if (request.RequestUri is not { } destination || !bound.MaySendTo(destination))
        {
            return NotBound(auth.SecretRef, request.RequestUri);
        }

        if (!Protects(destination))
        {
            return Insecure(auth.SecretRef, destination);
        }

        if (auth.Scheme == AuthScheme.OAuth2ClientCredentials
            && (!Uri.TryCreate(auth.TokenUrl, UriKind.Absolute, out var tokenUrl) || !bound.MaySendTo(tokenUrl)))
        {
            return NotBound(auth.SecretRef, tokenUrl);
        }

        if (auth.Scheme == AuthScheme.OAuth2ClientCredentials && !Protects(new Uri(auth.TokenUrl!)))
        {
            return Insecure(auth.SecretRef, new Uri(auth.TokenUrl!));
        }

        var secret = bound.Value;

        redactor.Add(secret);
        switch (auth.Scheme)
        {
            case AuthScheme.ApiKey when auth.HeaderName is { Length: > 0 } header:
                request.Headers.TryAddWithoutValidation(header, secret);
                break;
            case AuthScheme.ApiKey:
                var separator = request.RequestUri!.Query.Length > 0 ? '&' : '?';
                request.RequestUri = new Uri($"{request.RequestUri}{separator}{Uri.EscapeDataString(auth.QueryParameter!)}={Uri.EscapeDataString(secret)}");
                break;
            case AuthScheme.Basic:
                var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{auth.Username}:{secret}"));
                redactor.Add(basic);
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
                break;
            case AuthScheme.OAuth2ClientCredentials:
                var token = await oauth.GetTokenAsync(definition, secret, cancellationToken);
                if (token.IsFailure)
                {
                    return token;
                }

                redactor.Add(token.Value);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);
                break;
            case AuthScheme.Hmac:
                return Sign(request, prepared, auth, secret, redactor, cancellationToken);
            default:
                // Fail closed: a scheme this engine doesn't know must never become an unauthenticated request.
                return Result.Failure(Error.Validation(UnknownSchemeCode, $"'{auth.Scheme}' is not an authentication scheme."));
        }

        return Result.Success();
    }

    private Result Sign(
        HttpRequestMessage request, PreparedRequest prepared, ConnectorAuth auth, string secret, SecretRedactor redactor, CancellationToken cancellationToken)
    {
        var timestamp = clock.GetUtcNow().ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        var scope = TemplateScope.Empty
            .With("method", prepared.Method.Method)
            .With("path", prepared.Url.AbsolutePath)
            .With("query", prepared.Url.Query.TrimStart('?'))
            .With("body", prepared.Body ?? string.Empty)
            .With("timestamp", timestamp);
        var payload = templates.Render(auth.PayloadTemplate!, scope.ToGlobals(), cancellationToken);
        if (payload.IsFailure)
        {
            return payload;
        }

        var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(payload.Value));
        var signature = auth.Encoding == HmacEncoding.Base64 ? Convert.ToBase64String(mac) : Convert.ToHexStringLower(mac);
        redactor.Add(signature);
        request.Headers.TryAddWithoutValidation(auth.HeaderName!, signature);
        if (auth.TimestampHeader is { Length: > 0 } timestampHeader)
        {
            request.Headers.TryAddWithoutValidation(timestampHeader, timestamp);
        }

        return Result.Success();
    }
}
