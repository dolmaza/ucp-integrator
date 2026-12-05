using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Ucp.Negotiation;
using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Application.Linking;

/// <summary>The buyer a request acts for: the linked identity of its token, when that token may manage checkouts.</summary>
internal sealed class SessionLinkedIdentity : ILinkedIdentityResolver
{
    public Task<LinkedIdentity?> ResolveAsync(UcpSession ucp, CancellationToken cancellationToken) =>
        Task.FromResult(ucp.Buyer is { } buyer && buyer.HasScope(LinkingScopes.CheckoutManage) ? buyer : null);
}
