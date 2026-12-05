using UcpIntegrator.BuildingBlocks.Domain;

namespace UcpIntegrator.Domain.Agents;

/// <summary>
/// A pre-shared key a private partner may send instead of, or with, a request signature. Only its SHA-256 hash is
/// kept; the prefix finds it without scanning, and is all an admin ever sees again.
/// </summary>
public sealed class AgentApiKey : Entity<Guid>
{
    public const int MaxLabelLength = 100;

    internal AgentApiKey(Guid id, AgentId agentId, string prefix, string hash, string label, DateTimeOffset now)
        : base(id)
    {
        AgentId = agentId;
        Prefix = prefix;
        Hash = hash;
        Label = label;
        CreatedAt = now;
    }

    /// <summary>For EF Core materialization.</summary>
    private AgentApiKey()
        : base(Guid.Empty)
    {
        Prefix = string.Empty;
        Hash = string.Empty;
        Label = string.Empty;
    }

    public AgentId AgentId { get; }

    public string Prefix { get; }

    /// <summary>Lower-case hex SHA-256 of the whole key.</summary>
    public string Hash { get; }

    public string Label { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public bool IsActive => RevokedAt is null;

    internal void Revoke(DateTimeOffset now) => RevokedAt ??= now;
}
