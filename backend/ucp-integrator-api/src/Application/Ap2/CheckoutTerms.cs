using System.Text.Json.Nodes;

namespace UcpIntegrator.Application.Ap2;

/// <summary>
/// The terms a buyer approves in a checkout mandate: the session, its currency, every line (item, quantity, amounts)
/// and the totals (ap2-mandates.md, Verify Terms Match). Anything else may change without new approval.
/// </summary>
public static class CheckoutTerms
{
    /// <returns>Null when <paramref name="approved"/> has the same terms as <paramref name="current"/>; else what differs.</returns>
    public static string? Difference(JsonObject approved, JsonObject current)
    {
        if (!Same(approved["id"], current["id"]))
        {
            return "The mandate approves a different checkout.";
        }

        if (!Same(approved["currency"], current["currency"]))
        {
            return "The checkout's currency changed since the buyer approved it.";
        }

        if (!JsonNode.DeepEquals(Lines(approved), Lines(current)))
        {
            return "The checkout's items or their prices changed since the buyer approved it.";
        }

        return JsonNode.DeepEquals(Totals(approved), Totals(current)) ? null : "The checkout's totals changed since the buyer approved it.";
    }

    private static bool Same(JsonNode? a, JsonNode? b) => a is not null && JsonNode.DeepEquals(a, b);

    private static JsonArray Lines(JsonObject checkout) =>
        [.. (checkout["line_items"] as JsonArray ?? []).Select(line => (JsonNode)new JsonObject
        {
            ["id"] = line?["id"]?.DeepClone(),
            ["item"] = line?["item"]?["id"]?.DeepClone(),
            ["quantity"] = line?["quantity"]?.DeepClone(),
            ["totals"] = Totals(line as JsonObject),
        })];

    /// <summary>Totals by type, in a fixed order, so the order an implementation lists them in does not matter.</summary>
    private static JsonArray Totals(JsonObject? owner) =>
        [.. (owner?["totals"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .Select(t => (Type: t["type"]?.ToJsonString() ?? string.Empty, Amount: t["amount"]?.ToJsonString() ?? string.Empty))
            .OrderBy(t => t.Type, StringComparer.Ordinal)
            .ThenBy(t => t.Amount, StringComparer.Ordinal)
            .Select(t => (JsonNode)new JsonArray(t.Type, t.Amount))];
}
