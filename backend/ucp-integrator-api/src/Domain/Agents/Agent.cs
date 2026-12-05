using UcpIntegrator.BuildingBlocks.Domain;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Domain.Agents;

/// <summary>
/// An agent platform known to this store, identified by its UCP profile URL (ADR-0007, agent registry). Platforms
/// that authenticate land here on first contact with the status the security policy gives new agents; an admin may
/// also register a partner up front.
/// </summary>
public sealed class Agent : AggregateRoot<AgentId>
{
    public const int MaxProfileUrlLength = 2048;
    public const int MaxNameLength = 100;
    public const int MaxRateLimitPerMinute = 100_000;
    public const int MaxActiveApiKeys = 5;

    private readonly List<AgentApiKey> _apiKeys = [];

    private Agent(AgentId id, string profileUrl, string name, AgentStatus status, bool registered, DateTimeOffset now)
        : base(id)
    {
        ProfileUrl = profileUrl;
        Name = name;
        Status = status;
        RegisteredByAdmin = registered;
        CreatedAt = now;
        UpdatedAt = now;
        StatusChangedAt = now;
    }

    /// <summary>For EF Core materialization.</summary>
    private Agent()
        : base(default)
    {
        ProfileUrl = string.Empty;
        Name = string.Empty;
    }

    /// <summary>The absolute URL of the platform's UCP profile: the identity requests authenticate as.</summary>
    public string ProfileUrl { get; }

    public string Name { get; private set; }

    public AgentStatus Status { get; private set; }

    /// <summary>An admin added it, rather than it turning up on its own.</summary>
    public bool RegisteredByAdmin { get; }

    /// <summary>Requests a minute; null follows the security policy's default.</summary>
    public int? RateLimitPerMinute { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset StatusChangedAt { get; private set; }

    public int Revision { get; private set; } = 1;

    public IReadOnlyList<AgentApiKey> ApiKeys => _apiKeys.AsReadOnly();

    /// <summary>A platform seen for the first time, already authenticated as <paramref name="profileUrl"/>.</summary>
    public static Result<Agent> Discover(string profileUrl, AgentStatus initialStatus, DateTimeOffset now) =>
        Create(profileUrl, name: null, initialStatus, registered: false, now);

    /// <summary>An admin vouches for a platform before it calls: it starts allowed.</summary>
    public static Result<Agent> Register(string profileUrl, string? name, DateTimeOffset now) =>
        Create(profileUrl, name, AgentStatus.Allowed, registered: true, now);

    /// <summary>The form profile URLs are compared in: absolute, https, no credentials or fragment.</summary>
    public static Result<string> NormalizeProfileUrl(string? value, bool allowHttp = false)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > MaxProfileUrlLength
            || !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var url)
            || !(url.Scheme == Uri.UriSchemeHttps || (allowHttp && url.Scheme == Uri.UriSchemeHttp))
            || !string.IsNullOrEmpty(url.UserInfo) || !string.IsNullOrEmpty(url.Fragment))
        {
            return AgentErrors.ProfileUrlInvalid;
        }

        return url.AbsoluteUri;
    }

    public Result Approve(DateTimeOffset now) => ChangeStatus(AgentStatus.Allowed, now);

    public Result Deny(DateTimeOffset now) => ChangeStatus(AgentStatus.Denied, now);

    public Result Rename(string? name, DateTimeOffset now)
    {
        var normalized = NormalizeName(name, ProfileUrl);
        if (normalized.IsFailure)
        {
            return normalized;
        }

        Name = normalized.Value;
        Touch(now);
        return Result.Success();
    }

    /// <param name="perMinute">Null to follow the policy default.</param>
    public Result SetRateLimit(int? perMinute, DateTimeOffset now)
    {
        if (perMinute is < 1 or > MaxRateLimitPerMinute)
        {
            return Result.Failure(AgentErrors.RateLimitInvalid);
        }

        RateLimitPerMinute = perMinute;
        Touch(now);
        return Result.Success();
    }

    /// <summary>Records a new key; the caller generated it and hands over only its prefix and hash.</summary>
    public Result<AgentApiKey> IssueApiKey(string prefix, string hash, string? label, DateTimeOffset now)
    {
        var text = label?.Trim() ?? string.Empty;
        if (text.Length > AgentApiKey.MaxLabelLength)
        {
            return AgentErrors.ApiKeyLabelInvalid;
        }

        if (_apiKeys.Count(k => k.IsActive) >= MaxActiveApiKeys)
        {
            return AgentErrors.TooManyApiKeys;
        }

        var key = new AgentApiKey(Guid.CreateVersion7(), Id, prefix, hash, text, now);
        _apiKeys.Add(key);
        Touch(now);
        return key;
    }

    /// <summary>Revoking a revoked key again is a no-op.</summary>
    public Result RevokeApiKey(Guid keyId, DateTimeOffset now)
    {
        if (_apiKeys.FirstOrDefault(k => k.Id == keyId) is not { } key)
        {
            return Result.Failure(AgentErrors.ApiKeyNotFound);
        }

        if (key.IsActive)
        {
            key.Revoke(now);
            Touch(now);
        }

        return Result.Success();
    }

    private static Result<Agent> Create(string profileUrl, string? name, AgentStatus status, bool registered, DateTimeOffset now)
    {
        var url = NormalizeProfileUrl(profileUrl, allowHttp: true);
        if (url.IsFailure)
        {
            return url.Error;
        }

        var normalizedName = NormalizeName(name, url.Value);
        return normalizedName.IsFailure
            ? normalizedName.Error
            : new Agent(AgentId.New(), url.Value, normalizedName.Value, status, registered, now);
    }

    /// <summary>Without a name the agent goes by its profile's host.</summary>
    private static Result<string> NormalizeName(string? name, string profileUrl)
    {
        var text = string.IsNullOrWhiteSpace(name) ? new Uri(profileUrl).Host : name.Trim();
        return text.Length is 0 or > MaxNameLength ? AgentErrors.NameInvalid : text;
    }

    private Result ChangeStatus(AgentStatus status, DateTimeOffset now)
    {
        if (Status != status)
        {
            Status = status;
            StatusChangedAt = now;
            Touch(now);
        }

        return Result.Success();
    }

    private void Touch(DateTimeOffset now)
    {
        UpdatedAt = now;
        Revision++;
    }
}
