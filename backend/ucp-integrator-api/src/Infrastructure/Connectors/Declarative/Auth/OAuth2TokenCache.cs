using System.Collections.Concurrent;

using System.Net.Http.Headers;

using System.Security.Cryptography;

using System.Text;

using System.Text.Json;

using UcpIntegrator.BuildingBlocks.Results;

using UcpIntegrator.Domain.Connectors.Definitions;

using UcpIntegrator.Infrastructure.Connectors.Declarative.Outbound;



namespace UcpIntegrator.Infrastructure.Connectors.Declarative.Auth;



/// <summary>

/// OAuth 2.0 client credentials (RFC 6749 §4.4) with the token reused until shortly before it expires. The

/// cache key includes a hash of the secret, so rotating the secret fetches a new token.

/// </summary>

internal sealed class OAuth2TokenCache(IHttpClientFactory http, TimeProvider clock)

{

    public const string ErrorCode = "Auth.TokenRequestFailed";



    private static readonly TimeSpan RefreshMargin = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);



    private readonly ConcurrentDictionary<string, (string Token, DateTimeOffset ExpiresAt)> _tokens = new(StringComparer.Ordinal);



    public async Task<Result<string>> GetTokenAsync(ConnectorDefinition definition, string clientSecret, CancellationToken cancellationToken)

    {

        var auth = definition.Auth;

        var key = string.Join('|', auth.TokenUrl, auth.ClientId, auth.Scope, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(clientSecret))));

        if (_tokens.TryGetValue(key, out var cached) && cached.ExpiresAt > clock.GetUtcNow())

        {

            return cached.Token;

        }



        if (!Uri.TryCreate(auth.TokenUrl, UriKind.Absolute, out var tokenUrl) || !OutboundUrlPolicy.IsAllowed(tokenUrl, definition))

        {

            return Error.Validation(ErrorCode, "The token URL must be under the base URL or one of the allowed URLs.");

        }



        Dictionary<string, string> form = new() { ["grant_type"] = "client_credentials" };

        if (!string.IsNullOrWhiteSpace(auth.Scope))

        {

            form["scope"] = auth.Scope;

        }



        using var request = new HttpRequestMessage(HttpMethod.Post, tokenUrl) { Content = new FormUrlEncodedContent(form) };

        request.Headers.Authorization = new AuthenticationHeaderValue(

            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Uri.EscapeDataString(auth.ClientId!)}:{Uri.EscapeDataString(clientSecret)}")));



        string accessToken;
        TimeSpan lifetime;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(RequestTimeout);
        try
        {
            using var response = await http.CreateClient(ConnectorHttp.ClientName).SendAsync(request, deadline.Token);
            if (!response.IsSuccessStatusCode)
            {
                return Error.Failure(ErrorCode, $"The token endpoint answered {(int)response.StatusCode}.");
            }

            using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(deadline.Token));
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("access_token", out var token)
                || token.ValueKind != JsonValueKind.String
                || token.GetString() is not { Length: > 0 } issued)
            {
                return Error.Failure(ErrorCode, "The token endpoint returned no access_token.");
            }

            accessToken = issued;
            lifetime = document.RootElement.TryGetProperty("expires_in", out var expires) && expires.TryGetInt32(out var seconds)
                ? TimeSpan.FromSeconds(seconds)
                : TimeSpan.FromMinutes(5);
        }
        catch (HttpRequestException exception)
        {
            return Error.Failure(ErrorCode, $"The token endpoint could not be reached: {exception.Message}");
        }
        catch (JsonException)
        {
            return Error.Failure(ErrorCode, "The token endpoint's response is not JSON.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error.Failure(ErrorCode, $"The token endpoint did not answer within {RequestTimeout.TotalSeconds:0} seconds.");
        }

        _tokens[key] = (accessToken, clock.GetUtcNow() + lifetime - RefreshMargin);

        return accessToken;

    }

}

