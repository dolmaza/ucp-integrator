using UcpIntegrator.Application.Ucp.Negotiation;

namespace UcpIntegrator.Application.Abstractions.Identity;

/// <summary>A buyer who linked their store account to the calling agent (identity linking, ADR-0008).</summary>
/// <param name="Id">The link's own id, stable across requests.</param>
/// <param name="CustomerRef">The buyer's customer reference on the platform.</param>
public sealed record LinkedIdentity(string Id, string CustomerRef);

/// <summary>
/// Resolves the linked buyer identity a request acts for. Identity linking arrives in PLAN Phase 7; until then nothing
/// resolves, and the saved-card path, which needs one, is never usable.
/// </summary>
public interface ILinkedIdentityResolver
{
    Task<LinkedIdentity?> ResolveAsync(UcpSession ucp, CancellationToken cancellationToken);
}
