using System.Text.Json;
using System.Text.Json.Nodes;

namespace UcpIntegrator.Application.Ap2;

/// <summary>
/// Evaluates the constraints of open checkout mandates against the checkout an agent closed them on (checkout_mandate.md,
/// Constraints). Only revealed elements count, and a constraint type this gateway does not know fails, as AP2 requires.
/// </summary>
public static class MandateConstraints
{
    public const string AllowedMerchants = "checkout.allowed_merchants";
    public const string LineItems = "checkout.line_items";

    /// <summary>Bounds the flow graph a mandate can make the gateway build.</summary>
    private const int MaxRequirements = 100;

    /// <param name="merchantHosts">The hosts this business answers to (storefront, gateway), compared with each allowed merchant's <c>website</c>.</param>
    /// <returns>Null when every constraint holds.</returns>
    public static Ap2Failure? Evaluate(IReadOnlyList<JsonObject> openMandates, JsonObject checkout, IReadOnlyCollection<string> merchantHosts)
    {
        foreach (var open in openMandates)
        {
            // Required, as in the AP2 reference models: a mandate that shows no `constraints` (left out, or made
            // selectively disclosable and withheld by the agent) must not read as a mandate without limits.
            if (open["constraints"] is not JsonArray constraints)
            {
                return Ap2Failure.ScopeMismatch("The open mandate must carry a `constraints` array.");
            }

            foreach (var constraint in constraints)
            {
                var failure = constraint is JsonObject c
                    ? CompactJws.Text(c, "type") switch
                    {
                        AllowedMerchants => Merchants(c, merchantHosts),
                        LineItems => Items(c, checkout),
                        var other => Ap2Failure.ScopeMismatch($"The open mandate has a constraint this business cannot evaluate (`{other}`)."),
                    }
                    : Ap2Failure.ScopeMismatch("An open mandate constraint is not an object.");
                if (failure is not null)
                {
                    return failure;
                }
            }
        }

        return null;
    }

    private static Ap2Failure? Merchants(JsonObject constraint, IReadOnlyCollection<string> merchantHosts)
    {
        var allowed = constraint["allowed"] as JsonArray ?? [];
        // A UCP checkout names no merchant object, so this business is known by its hosts: an allowed merchant's
        // website, or its id when that is a host name (AP2 matches by id first, then website).
        var matches = allowed.OfType<JsonObject>().Any(m =>
            (CompactJws.Text(m, "id") is { } id && merchantHosts.Any(h => SameHost(id, h)))
            || (Uri.TryCreate(CompactJws.Text(m, "website"), UriKind.Absolute, out var website)
                && merchantHosts.Any(h => SameHost(website.Host, h))));
        return matches ? null : Ap2Failure.ScopeMismatch("The open mandate does not allow purchases from this business.");
    }

    /// <summary>
    /// Every requirement is met by its own items and every checkout item meets one requirement: a maximum flow from
    /// the requirements (capacity: their quantity) to the checkout's item ids (capacity: their quantity) that equals both totals.
    /// </summary>
    private static Ap2Failure? Items(JsonObject constraint, JsonObject checkout)
    {
        if (constraint["items"] is not JsonArray requirements || requirements.Count > MaxRequirements)
        {
            return Ap2Failure.ScopeMismatch($"The line items constraint needs between 1 and {MaxRequirements} `items`.");
        }

        Dictionary<string, long> bought = new(StringComparer.Ordinal);
        foreach (var line in checkout["line_items"] as JsonArray ?? [])
        {
            if (line?["item"]?["id"] is not JsonValue id || id.GetValueKind() != JsonValueKind.String || !Quantity(line["quantity"], out var quantity))
            {
                return Ap2Failure.ScopeMismatch("The approved checkout has a line item without an item id or quantity.");
            }

            bought[id.GetValue<string>()] = bought.GetValueOrDefault(id.GetValue<string>()) + quantity;
        }

        List<(long Quantity, HashSet<string> Acceptable)> needs = [];
        foreach (var requirement in requirements)
        {
            if (requirement is not JsonObject r || !Quantity(r["quantity"], out var quantity))
            {
                return Ap2Failure.ScopeMismatch("A line items requirement has no valid `quantity`.");
            }

            var acceptable = (r["acceptable_items"] as JsonArray ?? [])
                .OfType<JsonObject>()
                .Select(i => CompactJws.Text(i, "id"))
                .OfType<string>()
                .ToHashSet(StringComparer.Ordinal);
            needs.Add((quantity, acceptable));
        }

        var demand = needs.Sum(n => n.Quantity);
        var supply = bought.Values.Sum();
        if (demand != supply || MaxFlow(needs, bought) != demand)
        {
            return Ap2Failure.ScopeMismatch("The checkout's items are not the ones the open mandate allows.");
        }

        return null;
    }

    private static long MaxFlow(List<(long Quantity, HashSet<string> Acceptable)> needs, Dictionary<string, long> bought)
    {
        // Nodes: 0 source, 1..n requirements, n+1..n+m items, n+m+1 sink.
        var items = bought.Keys.ToList();
        var n = needs.Count;
        var size = n + items.Count + 2;
        var sink = size - 1;
        var capacity = new long[size, size];
        for (var i = 0; i < n; i++)
        {
            capacity[0, i + 1] = needs[i].Quantity;
            for (var j = 0; j < items.Count; j++)
            {
                if (needs[i].Acceptable.Contains(items[j]))
                {
                    capacity[i + 1, n + 1 + j] = long.MaxValue / 4;
                }
            }
        }

        for (var j = 0; j < items.Count; j++)
        {
            capacity[n + 1 + j, sink] = bought[items[j]];
        }

        long flow = 0;
        while (true)
        {
            // Edmonds-Karp: shortest augmenting path by breadth-first search.
            var parent = Enumerable.Repeat(-1, size).ToArray();
            parent[0] = 0;
            var queue = new Queue<int>([0]);
            while (queue.Count > 0 && parent[sink] < 0)
            {
                var u = queue.Dequeue();
                for (var v = 0; v < size; v++)
                {
                    if (parent[v] < 0 && capacity[u, v] > 0)
                    {
                        parent[v] = u;
                        queue.Enqueue(v);
                    }
                }
            }

            if (parent[sink] < 0)
            {
                return flow;
            }

            var push = long.MaxValue;
            for (var v = sink; v != 0; v = parent[v])
            {
                push = Math.Min(push, capacity[parent[v], v]);
            }

            for (var v = sink; v != 0; v = parent[v])
            {
                capacity[parent[v], v] -= push;
                capacity[v, parent[v]] += push;
            }

            flow += push;
        }
    }

    private static bool Quantity(JsonNode? node, out long quantity)
    {
        return CompactJws.TryInteger(node, out quantity) && quantity is > 0 and <= 1_000_000;
    }

    private static bool SameHost(string a, string b) =>
        string.Equals(StripWww(a), StripWww(b), StringComparison.OrdinalIgnoreCase);

    private static string StripWww(string host) => host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host[4..] : host;
}
