using Microsoft.Extensions.DependencyInjection;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Domain.Security;

namespace UcpIntegrator.Infrastructure.Security;

/// <summary>The policy, re-read at most every <see cref="Lifetime"/> and at once after a change on this instance.</summary>
internal sealed class SecurityPolicySource(IServiceScopeFactory scopes, TimeProvider clock) : ISecurityPolicySource
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(10);

    private volatile Cached? _cached;

    public async Task<SecurityPolicySnapshot> GetAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (_cached is { } cached && cached.ExpiresAt > now)
        {
            return cached.Policy;
        }

        await using var scope = scopes.CreateAsyncScope();
        var saved = await scope.ServiceProvider.GetRequiredService<ISecurityPolicyRepository>().GetAsync(cancellationToken);
        var policy = SecurityPolicySnapshot.From(saved ?? SecurityPolicy.Defaults());
        _cached = new Cached(policy, now + Lifetime);
        return policy;
    }

    public void Invalidate() => _cached = null;

    private sealed record Cached(SecurityPolicySnapshot Policy, DateTimeOffset ExpiresAt);
}
