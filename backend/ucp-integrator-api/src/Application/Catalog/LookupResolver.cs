using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Ucp.Mapping;
using UcpIntegrator.Application.Ucp.Models.Catalog;

namespace UcpIntegrator.Application.Catalog;

/// <summary>
/// Correlates requested identifiers with the variants they resolved to (catalog/lookup.md, Client Correlation):
/// a variant id matches its variant <c>exact</c>; a product id features the product's first available variant.
/// </summary>
internal static class LookupResolver
{
    public static IReadOnlyList<ProductView> Resolve(IReadOnlyList<string> requested, IReadOnlyList<CanonicalProduct> found)
    {
        List<ProductView> products = [];
        foreach (var product in found.DistinctBy(p => p.Id))
        {
            var view = ProductMapping.ToView(product);
            var featured = view.Variants.FirstOrDefault(v => v.Availability?.Available == true) ?? (view.Variants.Count > 0 ? view.Variants[0] : null);
            var withInputs = view with
            {
                Variants =
                [
                    .. view.Variants
                        .Select(v => v with { Inputs = Inputs(requested, product.Id, v, v == featured) })
                        .Where(v => v.Inputs is { Count: > 0 }),
                ],
            };
            if (withInputs.Variants.Count > 0)
            {
                products.Add(withInputs);
            }
        }

        return products;
    }

    public static IReadOnlyList<string> Unresolved(IReadOnlyList<string> requested, IReadOnlyList<ProductView> products)
    {
        HashSet<string> resolved = [.. products.SelectMany(p => p.Variants).SelectMany(v => v.Inputs ?? []).Select(i => i.Id)];
        return [.. requested.Where(id => !resolved.Contains(id))];
    }

    private static List<InputCorrelation> Inputs(IReadOnlyList<string> requested, string productId, VariantView variant, bool featured)
    {
        List<InputCorrelation> inputs = [];
        foreach (var id in requested)
        {
            if (id == variant.Id)
            {
                inputs.Add(new InputCorrelation(id, "exact"));
            }
            else if (id == productId && featured)
            {
                inputs.Add(new InputCorrelation(id, "featured"));
            }
        }

        return inputs;
    }
}
