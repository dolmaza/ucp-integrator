using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Ucp.Mapping;

public static class LineItemMapping
{
    /// <summary>The line's id: the platform's own when it has one, else the item id (one line per item).</summary>
    public static string IdOf(CartLine line) => line.Id ?? ItemReference.Format(line.ProductId, line.VariantId);

    public static UcpLineItem ToUcp(CartLine line)
    {
        var subtotal = line.UnitPrice.AmountMinor * line.Quantity;
        List<UcpTotal> totals = [new("subtotal", subtotal)];
        if (line.LineTotal.AmountMinor < subtotal)
        {
            totals.Add(new UcpTotal("items_discount", line.LineTotal.AmountMinor - subtotal));
        }

        totals.Add(new UcpTotal("total", line.LineTotal.AmountMinor));
        return new UcpLineItem(
            IdOf(line),
            new UcpItem(ItemReference.Format(line.ProductId, line.VariantId), line.Title, line.UnitPrice.AmountMinor),
            line.Quantity,
            totals);
    }

    /// <summary>The requested lines as platform cart lines; repeated items are merged into one line.</summary>
    public static Result<IReadOnlyList<CartLineInput>> ToCanonical(IReadOnlyList<UcpLineItemRequest>? lines, int maxLines)
    {
        if (lines is null)
        {
            return UcpErrors.InvalidRequest("`line_items` is required.");
        }

        if (lines.Count > maxLines)
        {
            return UcpErrors.InvalidRequest($"A checkout holds at most {maxLines} line items.");
        }

        Dictionary<ItemReference, long> quantities = [];
        List<ItemReference> order = [];
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line?.Item is null || !ItemReference.TryParse(line.Item.Id, out var reference))
            {
                return UcpErrors.InvalidRequest($"`line_items[{i}].item.id` is required.");
            }

            if (line.Quantity < 1)
            {
                return UcpErrors.InvalidRequest($"`line_items[{i}].quantity` must be at least 1.");
            }

            if (!quantities.TryAdd(reference, line.Quantity))
            {
                quantities[reference] += line.Quantity;
            }
            else
            {
                order.Add(reference);
            }
        }

        if (quantities.Values.Any(q => q > int.MaxValue))
        {
            return UcpErrors.InvalidRequest("A line item quantity is too large.");
        }

        return order.Select(r => new CartLineInput(r.ProductId, (int)quantities[r], r.VariantId)).ToList();
    }

    public static bool SameLines(IReadOnlyList<CartLine> current, IReadOnlyList<CartLineInput> requested) =>
        current.Count == requested.Count
        && requested.All(r => current.Any(c => c.ProductId == r.ProductId && c.VariantId == r.VariantId && c.Quantity == r.Quantity));
}
