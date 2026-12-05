namespace UcpIntegrator.Application.Ucp.Mapping;

/// <summary>
/// The UCP item id of a purchasable thing: the product id, or <c>{productId}::{variantId}</c> for a variant, so an
/// agent's item id always carries the product the platform cart needs alongside the variant.
/// </summary>
public readonly record struct ItemReference(string ProductId, string? VariantId)
{
    private const string Separator = "::";

    public static string Format(string productId, string? variantId) =>
        variantId is null ? productId : productId + Separator + variantId;

    public static bool TryParse(string? value, out ItemReference reference)
    {
        reference = default;
        if (string.IsNullOrWhiteSpace(value) || value.Length > 512)
        {
            return false;
        }

        var split = value.IndexOf(Separator, StringComparison.Ordinal);
        if (split < 0)
        {
            reference = new ItemReference(value, null);
            return true;
        }

        var productId = value[..split];
        var variantId = value[(split + Separator.Length)..];
        if (productId.Length == 0 || variantId.Length == 0)
        {
            return false;
        }

        reference = new ItemReference(productId, variantId);
        return true;
    }

    public override string ToString() => Format(ProductId, VariantId);
}
