using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Catalog;
using UcpIntegrator.Application.Ucp.Models.Catalog;

namespace UcpIntegrator.Application.UnitTests.Ucp;

public sealed class LookupResolverTests
{
    private static readonly CanonicalProduct Wine = new(
        "101", "Saperavi", new Money(3450, "GEL"), Available: true,
        Variants: [new CanonicalVariant("75cl", "75 cl", Available: false), new CanonicalVariant("150cl", "Magnum", Available: true, new Money(6500, "GEL"))]);

    [Fact]
    public void ProductId_FeaturesTheFirstAvailableVariant()
    {
        var products = LookupResolver.Resolve(["101"], [Wine]);

        var variant = products.Should().ContainSingle().Subject.Variants.Should().ContainSingle().Subject;
        variant.Id.Should().Be("101::150cl");
        variant.Inputs.Should().Equal(new InputCorrelation("101", "featured"));
    }

    [Fact]
    public void VariantAndProductIds_ResolveOnceEachWithTheirMatch()
    {
        var products = LookupResolver.Resolve(["101::75cl", "101"], [Wine, Wine]);

        var product = products.Should().ContainSingle().Subject;
        product.Variants.Select(v => (v.Id, v.Inputs!.Single().Match)).Should().Equal(("101::75cl", "exact"), ("101::150cl", "featured"));
        LookupResolver.Unresolved(["101::75cl", "101", "999"], products).Should().Equal("999");
    }
}
