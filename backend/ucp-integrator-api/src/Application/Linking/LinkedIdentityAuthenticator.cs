using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Abstractions.Linking;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Application.Linking;

/// <summary>
/// Reads the user identity token an agent sends on a UCP request (<c>Authorization: Bearer</c>, identity linking,
/// Token Usage). It must be live and issued to a client of the agent making the request. Without identity linking
/// active, the header is ignored and the request is a guest's.
/// </summary>
public sealed class LinkedIdentityAuthenticator(IdentityLinkingReadiness readiness, IOAuthTokenStore tokens, ILinkingProtector protector)
{
    public async Task<BearerOutcome> AuthenticateAsync(string? authorization, AgentId agent, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(authorization) || !authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return BearerOutcome.None;
        }

        if (!(await readiness.StatusAsync(cancellationToken)).Active)
        {
            return BearerOutcome.None;
        }

        var token = authorization["Bearer ".Length..].Trim();
        if (token.Length is 0 or > 512 || await tokens.ValidateAccessAsync(token, cancellationToken) is not { } grant || grant.AgentId != agent.Value)
        {
            return BearerOutcome.Invalid;
        }

        return new BearerOutcome(new LinkedIdentity(grant.LinkId.ToString(), grant.CustomerRef, grant.Scopes, protector.OpenProfile(grant.SealedProfile)));
    }
}

/// <param name="Identity">The linked buyer; null for a guest.</param>
/// <param name="Rejected">A token was sent and is not good: the request is refused with 401.</param>
public sealed record BearerOutcome(LinkedIdentity? Identity, bool Rejected = false)
{
    public static readonly BearerOutcome None = new(Identity: null);
    public static readonly BearerOutcome Invalid = new(null, Rejected: true);
}
