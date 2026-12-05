using UcpIntegrator.Application.Linking;
using UcpIntegrator.Application.Ucp.Negotiation;

namespace UcpIntegrator.Application.Abstractions.Identity;

/// <summary>A buyer who linked their store account to the calling agent (identity linking, ADR-0008).</summary>
/// <param name="Id">The link's own id, stable across requests.</param>
/// <param name="CustomerRef">The buyer's customer reference on the platform.</param>
/// <param name="Scopes">What the agent's token lets it do for the buyer; null grants everything (tests).</param>
/// <param name="Profile">The buyer's details as the platform gave them when they linked.</param>
public sealed record LinkedIdentity(string Id, string CustomerRef, IReadOnlyList<string>? Scopes = null, LinkedProfile? Profile = null)
{
    public bool HasScope(string scope) => Scopes is null || Scopes.Contains(scope, StringComparer.Ordinal);
}

/// <summary>Resolves the linked buyer identity a request acts for: the one its bearer token names (<see cref="UcpSession.Buyer"/>).</summary>
public interface ILinkedIdentityResolver
{
    Task<LinkedIdentity?> ResolveAsync(UcpSession ucp, CancellationToken cancellationToken);
}
