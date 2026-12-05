using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Ucp.Negotiation;

namespace UcpIntegrator.Api.EndToEndTests.Ucp;

/// <summary>Stands in for identity linking (PLAN Phase 7): requests from <see cref="ProfileUrl"/> act for <see cref="Identity"/>.</summary>
public sealed class TestLinkedIdentities : ILinkedIdentityResolver
{
    public string? ProfileUrl { get; set; }

    public LinkedIdentity? Identity { get; set; }

    public Task<LinkedIdentity?> ResolveAsync(UcpSession ucp, CancellationToken cancellationToken) =>
        Task.FromResult(ucp.AgentProfileUrl == ProfileUrl ? Identity : null);
}
