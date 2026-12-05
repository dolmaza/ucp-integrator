using UcpIntegrator.BuildingBlocks.Domain;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Domain.Linking;

/// <summary>
/// A shopper's store account linked to an agent platform (ADR-0008): the platform's tokens act for this customer.
/// One per client and customer; linking again refreshes it and replaces its tokens. The phone and the customer's
/// details are sealed by the caller (ADR-0007); only a masked phone is kept readable, for the console.
/// </summary>
public sealed class IdentityLink : AggregateRoot<IdentityLinkId>
{
    private IdentityLink(
        IdentityLinkId id, OAuthClientId clientId, AgentId agentId, string customerRef, string phoneHash, string maskedPhone, string sealedProfile,
        string[] scopes, string locale, DateTimeOffset now)
        : base(id)
    {
        Locale = locale;
        ClientId = clientId;
        AgentId = agentId;
        CustomerRef = customerRef;
        PhoneHash = phoneHash;
        MaskedPhone = maskedPhone;
        SealedProfile = sealedProfile;
        Scopes = scopes;
        CreatedAt = now;
        LinkedAt = now;
    }

    /// <summary>For EF Core materialization.</summary>
    private IdentityLink()
        : base(default)
    {
        CustomerRef = string.Empty;
        PhoneHash = string.Empty;
        MaskedPhone = string.Empty;
        SealedProfile = string.Empty;
        Locale = string.Empty;
    }

    public OAuthClientId ClientId { get; }

    public AgentId AgentId { get; }

    public string CustomerRef { get; }

    public string PhoneHash { get; private set; }

    public string MaskedPhone { get; private set; }

    /// <summary>Phone, name and email as the platform gave them when the shopper linked, sealed.</summary>
    public string SealedProfile { get; private set; }

    public string[] Scopes { get; private set; } = [];

    /// <summary>The language the shopper signed in in; texts to them use it.</summary>
    public string Locale { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    /// <summary>When the shopper last signed in to link.</summary>
    public DateTimeOffset LinkedAt { get; private set; }

    public DateTimeOffset? LastUsedAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public string? RevokedReason { get; private set; }

    public int Revision { get; private set; } = 1;

    public bool IsActive => RevokedAt is null;

    public static IdentityLink Create(AuthorizationRequest request, string customerRef, string phoneHash, string maskedPhone, string sealedProfile, DateTimeOffset now) =>
        new(IdentityLinkId.New(), request.ClientId, request.AgentId, customerRef, phoneHash, maskedPhone, sealedProfile, request.Scopes, request.Locale, now);

    /// <summary>The shopper linked again: the latest details and scopes apply.</summary>
    public void Relink(AuthorizationRequest request, string phoneHash, string maskedPhone, string sealedProfile, DateTimeOffset now)
    {
        PhoneHash = phoneHash;
        MaskedPhone = maskedPhone;
        SealedProfile = sealedProfile;
        Scopes = [.. request.Scopes];
        Locale = request.Locale;
        LinkedAt = now;
        Revision++;
    }

    public void Revoke(string reason, DateTimeOffset now)
    {
        if (RevokedAt is null)
        {
            RevokedAt = now;
            RevokedReason = reason;
            Revision++;
        }
    }
}
