using UcpIntegrator.Application.Ucp.Models.Profile;

namespace UcpIntegrator.Application.Ucp.Negotiation;

/// <summary>The capability intersection algorithm (overview, Intersection Algorithm).</summary>
public static class CapabilityNegotiator
{
    public static IReadOnlyDictionary<string, CapabilityDeclaration> Intersect(
        IReadOnlyDictionary<string, CapabilityDeclaration> business, IReadOnlyDictionary<string, IReadOnlySet<string>> platform)
    {
        var active = business
            .Where(b => platform.TryGetValue(b.Key, out var versions) && versions.Contains(b.Value.Version))
            .ToDictionary(b => b.Key, b => b.Value, StringComparer.Ordinal);

        bool pruned;
        do
        {
            string[] orphans = [.. active.Where(c => c.Value.IsExtension && !c.Value.Extends.Any(active.ContainsKey)).Select(c => c.Key)];
            foreach (var orphan in orphans)
            {
                active.Remove(orphan);
            }

            pruned = orphans.Length > 0;
        }
        while (pruned);

        return active;
    }
}
