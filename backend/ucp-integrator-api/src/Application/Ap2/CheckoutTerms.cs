using System.Text.Json.Nodes;

namespace UcpIntegrator.Application.Ap2;

/// <summary>
/// The terms a buyer approves in a checkout mandate (ap2-mandates.md, Verify Terms Match): everything in the checkout
/// the business signed, except what describes the state of the session and not the purchase. So the buyer, where and
/// how it is delivered, the discounts and the legal links are terms as much as the items and totals are: a mandate
/// approved for one address does not complete a checkout that now ships to another.
/// </summary>
public static class CheckoutTerms
{
    /// <summary>
    /// Members that are not terms. They say how this response was negotiated (<c>ucp</c>), where the session stands
    /// (<c>status</c>, <c>messages</c>, <c>expires_at</c>, <c>continue_url</c>, <c>order</c>) or carry the signature
    /// itself (<c>ap2</c>). Every other member, known today or added later, is compared.
    /// </summary>
    private static readonly string[] NotTerms = ["ucp", "status", "messages", "expires_at", "continue_url", "order", "ap2"];

    /// <returns>Null when <paramref name="approved"/> has the same terms as <paramref name="current"/>; else what differs.</returns>
    public static string? Difference(JsonObject approved, JsonObject current)
    {
        if (approved["id"] is null || !Same(approved["id"], current["id"]))
        {
            return "The mandate approves a different checkout.";
        }

        var (was, now) = (Terms(approved), Terms(current));
        foreach (var name in was.Select(m => m.Key).Union(now.Select(m => m.Key), StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            if (!Same(was[name], now[name]))
            {
                return name switch
                {
                    "currency" => "The checkout's currency changed since the buyer approved it.",
                    "line_items" => "The checkout's items or their prices changed since the buyer approved it.",
                    "totals" => "The checkout's totals changed since the buyer approved it.",
                    "fulfillment" => "Where or how the order is delivered changed since the buyer approved it.",
                    "buyer" => "The buyer's details changed since the buyer approved the checkout.",
                    "discounts" => "The checkout's discounts changed since the buyer approved it.",
                    _ => $"The checkout's `{name}` changed since the buyer approved it.",
                };
            }
        }

        return null;
    }

    /// <summary>Equal as JSON values: compared in canonical form (RFC 8785), so 10 and 10.0 are the same amount.</summary>
    private static bool Same(JsonNode? a, JsonNode? b) => Jcs.Canonicalize(a).AsSpan().SequenceEqual(Jcs.Canonicalize(b));

    private static JsonObject Terms(JsonObject checkout)
    {
        var terms = (JsonObject)checkout.DeepClone();
        foreach (var name in NotTerms)
        {
            terms.Remove(name);
        }

        if (terms["totals"] is JsonArray totals)
        {
            terms["totals"] = Sorted(totals);
        }

        foreach (var line in (terms["line_items"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (line["totals"] is JsonArray lineTotals)
            {
                line["totals"] = Sorted(lineTotals);
            }
        }

        foreach (var method in (terms["fulfillment"]?["methods"] as JsonArray ?? []).OfType<JsonObject>())
        {
            Chosen(method, "destinations", method["selected_destination_id"]);
            foreach (var group in (method["groups"] as JsonArray ?? []).OfType<JsonObject>())
            {
                Chosen(group, "options", group["selected_option_id"]);
            }
        }

        // Which methods the store could have used instead is an offer, like the options above.
        (terms["fulfillment"] as JsonObject)?.Remove("available_methods");
        return terms;
    }

    /// <summary>
    /// Keeps of a list of offers only the one the buyer chose. The others are not terms, and differ between requests:
    /// a linked buyer's saved addresses are listed only on requests that carry the link.
    /// </summary>
    private static void Chosen(JsonObject owner, string list, JsonNode? selectedId)
    {
        if (owner[list] is JsonArray offers)
        {
            owner[list] = new JsonArray([.. offers.OfType<JsonObject>()
                .Where(o => selectedId is not null && o["id"] is { } id && JsonNode.DeepEquals(id, selectedId))
                .Select(o => o.DeepClone())]);
        }
    }

    /// <summary>In a fixed order, so the order an implementation lists totals in does not matter.</summary>
    private static JsonArray Sorted(JsonArray totals) =>
        [.. totals.Select(t => (Key: Convert.ToHexString(Jcs.Canonicalize(t)), Node: t))
            .OrderBy(t => t.Key, StringComparer.Ordinal)
            .Select(t => t.Node?.DeepClone())];
}
