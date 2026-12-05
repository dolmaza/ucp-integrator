using UcpIntegrator.BuildingBlocks.Domain;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Domain.Linking;

/// <summary>
/// An agent platform registered to link shoppers' accounts (ADR-0015). UCP leaves client registration open, so an
/// Admin registers each client for one agent in the registry: tokens it obtains are honoured only on requests from
/// that agent. A public client (an on-device agent) has no secret and must use PKCE; a confidential one also
/// authenticates with a secret, stored only as a hash.
/// </summary>
public sealed class OAuthClient : AggregateRoot<OAuthClientId>
{
    public const int MaxNameLength = 100;
    public const int MaxRedirectUris = 10;
    public const int MaxRedirectUriLength = 2048;

    private OAuthClient(OAuthClientId id, AgentId agentId, string name, string[] redirectUris, bool confidential, DateTimeOffset now)
        : base(id)
    {
        AgentId = agentId;
        Name = name;
        RedirectUris = redirectUris;
        Confidential = confidential;
        CreatedAt = now;
        UpdatedAt = now;
    }

    /// <summary>For EF Core materialization.</summary>
    private OAuthClient()
        : base(default)
    {
        Name = string.Empty;
    }

    public AgentId AgentId { get; }

    public string Name { get; private set; }

    public string[] RedirectUris { get; private set; } = [];

    public bool Confidential { get; }

    /// <summary>SHA-256 of the client secret, hex; null for a public client.</summary>
    public string? SecretHash { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Set when an Admin disabled the client: it can no longer sign anyone in or use its tokens.</summary>
    public DateTimeOffset? DisabledAt { get; private set; }

    public int Revision { get; private set; } = 1;

    public bool IsActive => DisabledAt is null;

    /// <param name="secretHash">The hash of a new secret for a confidential client; ignored for a public one.</param>
    public static Result<OAuthClient> Register(
        AgentId agentId, string? name, IEnumerable<string> redirectUris, bool confidential, string? secretHash, DateTimeOffset now)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxNameLength)
        {
            return IdentityLinkingErrors.ClientNameInvalid;
        }

        var uris = NormalizeRedirectUris(redirectUris);
        if (uris is null)
        {
            return IdentityLinkingErrors.RedirectUrisInvalid;
        }

        if (confidential && string.IsNullOrEmpty(secretHash))
        {
            throw new ArgumentException("A confidential client needs a secret.", nameof(secretHash));
        }

        return new OAuthClient(OAuthClientId.New(), agentId, trimmed, uris, confidential, now) { SecretHash = confidential ? secretHash : null };
    }

    public Result Update(string? name, IEnumerable<string> redirectUris, DateTimeOffset now)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxNameLength)
        {
            return Result.Failure(IdentityLinkingErrors.ClientNameInvalid);
        }

        var uris = NormalizeRedirectUris(redirectUris);
        if (uris is null)
        {
            return Result.Failure(IdentityLinkingErrors.RedirectUrisInvalid);
        }

        Name = trimmed;
        RedirectUris = uris;
        Touch(now);
        return Result.Success();
    }

    public Result RotateSecret(string secretHash, DateTimeOffset now)
    {
        if (!Confidential)
        {
            return Result.Failure(IdentityLinkingErrors.ClientNotConfidential);
        }

        SecretHash = secretHash;
        Touch(now);
        return Result.Success();
    }

    public void Disable(DateTimeOffset now)
    {
        if (DisabledAt is null)
        {
            DisabledAt = now;
            Touch(now);
        }
    }

    public void Enable(DateTimeOffset now)
    {
        if (DisabledAt is not null)
        {
            DisabledAt = null;
            Touch(now);
        }
    }

    /// <summary>
    /// Exact string matching, except that a loopback redirect may use any port (RFC 8252 §7.3, as UCP identity linking
    /// requires): native apps get an ephemeral one.
    /// </summary>
    public bool AllowsRedirect(string? redirectUri)
    {
        if (string.IsNullOrEmpty(redirectUri))
        {
            return false;
        }

        if (RedirectUris.Contains(redirectUri, StringComparer.Ordinal))
        {
            return true;
        }

        return IsLoopback(redirectUri, out var requested) && RedirectUris.Any(r =>
            IsLoopback(r, out var registered)
            && requested.Scheme == registered.Scheme
            && string.Equals(requested.Host, registered.Host, StringComparison.Ordinal)
            && string.Equals(requested.AbsolutePath, registered.AbsolutePath, StringComparison.Ordinal)
            && string.Equals(requested.Query, registered.Query, StringComparison.Ordinal));
    }

    /// <returns>The distinct URIs, or null when any is not an acceptable redirect target.</returns>
    public static string[]? NormalizeRedirectUris(IEnumerable<string> redirectUris)
    {
        var uris = redirectUris.Select(u => u.Trim()).Where(u => u.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        return uris.Length is >= 1 and <= MaxRedirectUris && uris.All(IsAcceptable) ? uris : null;
    }

    private static bool IsAcceptable(string uri)
    {
        if (uri.Length > MaxRedirectUriLength || !Uri.TryCreate(uri, UriKind.Absolute, out var url) || uri.Contains('#', StringComparison.Ordinal)
            || !string.IsNullOrEmpty(url.UserInfo))
        {
            return false;
        }

        return url.Scheme == Uri.UriSchemeHttps
               || IsLoopback(uri, out _)
               // Private-use schemes of native apps are reverse domain names (RFC 8252 §7.1).
               || (url.Scheme.Contains('.', StringComparison.Ordinal) && url.Scheme != Uri.UriSchemeHttp);
    }

    private static bool IsLoopback(string uri, out Uri url) =>
        Uri.TryCreate(uri, UriKind.Absolute, out url!) && url.Scheme == Uri.UriSchemeHttp && url.Host is "127.0.0.1" or "[::1]";

    private void Touch(DateTimeOffset now)
    {
        UpdatedAt = now;
        Revision++;
    }
}
