namespace UcpIntegrator.Application.Ucp.Models.Catalog;

public sealed record ProductView
{
    public required string Id { get; init; }

    public required string Title { get; init; }

    public required DescriptionView Description { get; init; }

    public string? Url { get; init; }

    public IReadOnlyList<CategoryView>? Categories { get; init; }

    public required PriceRangeView PriceRange { get; init; }

    public PriceRangeView? ListPriceRange { get; init; }

    public IReadOnlyList<MediaView>? Media { get; init; }

    public required IReadOnlyList<VariantView> Variants { get; init; }
}
