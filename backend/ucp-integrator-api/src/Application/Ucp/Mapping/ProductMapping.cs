using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Ucp.Models.Catalog;

namespace UcpIntegrator.Application.Ucp.Mapping;

public static class ProductMapping
{
    /// <param name="variantFilter">Which variants to include (all when <c>null</c>), with lookup correlations.</param>
    public static ProductView ToView(CanonicalProduct product, Func<VariantView, VariantView?>? variantFilter = null)
    {
        var description = new DescriptionView(string.IsNullOrWhiteSpace(product.Description) ? product.Title : product.Description);
        IReadOnlyList<MediaView>? media = product.ImageUrls is { Count: > 0 } images
            ? [.. images.Where(IsWebUrl).Select(url => new MediaView("image", url))]
            : null;

        List<VariantView> variants = product.Variants is { Count: > 0 } declared
            ? [.. declared.Select(v => Variant(product, v, description))]
            : [SoleVariant(product, description, media)];
        if (variantFilter is not null)
        {
            variants = [.. variants.Select(variantFilter).OfType<VariantView>()];
        }

        var prices = variants.Count > 0 ? variants.Select(v => v.Price).ToList() : [Price(product.Price)];
        return new ProductView
        {
            Id = product.Id,
            Title = product.Title,
            Description = description,
            Url = IsWebUrl(product.Url) ? product.Url : null,
            Categories = product.Category is { Length: > 0 } category ? [new CategoryView(category)] : null,
            PriceRange = new PriceRangeView(prices.MinBy(p => p.Amount)!, prices.MaxBy(p => p.Amount)!),
            ListPriceRange = product.CompareAtPrice is { } compareAt ? new PriceRangeView(Price(compareAt), Price(compareAt)) : null,
            Media = media is { Count: > 0 } ? media : null,
            Variants = variants,
        };
    }

    private static VariantView SoleVariant(CanonicalProduct product, DescriptionView description, IReadOnlyList<MediaView>? media) => new()
    {
        Id = ItemReference.Format(product.Id, null),
        Sku = product.Sku,
        Title = product.Title,
        Description = description,
        Price = Price(product.Price),
        ListPrice = product.CompareAtPrice is { } compareAt ? Price(compareAt) : null,
        Availability = new AvailabilityView(product.Available, product.Available ? "in_stock" : "out_of_stock"),
        Media = media is { Count: > 0 } ? media : null,
    };

    private static VariantView Variant(CanonicalProduct product, CanonicalVariant variant, DescriptionView description) => new()
    {
        Id = ItemReference.Format(product.Id, variant.Id),
        Sku = variant.Sku,
        Title = variant.Title,
        Description = description,
        Price = Price(variant.Price ?? product.Price),
        Availability = new AvailabilityView(variant.Available, variant.Available ? "in_stock" : "out_of_stock"),
    };

    private static PriceView Price(Money money) => new(money.AmountMinor, money.Currency.ToUpperInvariant());

    private static bool IsWebUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
}
