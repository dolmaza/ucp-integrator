namespace UcpIntegrator.Application.Ucp.Models.Catalog;

public sealed record VariantView
{
    public required string Id { get; init; }

    public string? Sku { get; init; }

    public required string Title { get; init; }

    public required DescriptionView Description { get; init; }

    public required PriceView Price { get; init; }

    public PriceView? ListPrice { get; init; }

    public AvailabilityView? Availability { get; init; }

    public IReadOnlyList<MediaView>? Media { get; init; }

    /// <summary>Lookup only: which requested identifiers resolved to this variant.</summary>
    public IReadOnlyList<InputCorrelation>? Inputs { get; init; }
}
