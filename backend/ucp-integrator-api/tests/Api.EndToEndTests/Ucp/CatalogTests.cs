using System.Net;

namespace UcpIntegrator.Api.EndToEndTests.Ucp;

[Collection(UcpApiTestGroup.Name)]
public sealed class CatalogTests(UcpApiFactory factory)
{
    private static readonly string[] Categories = ["wine", "sweets"];

    private static IEnumerable<string?> Ids(System.Text.Json.Nodes.JsonNode body) => body["products"]!.AsArray().Select(p => p!["id"].Str());

    [Fact]
    public async Task Search_FindsProductsWithPricesInMinorUnits()
    {
        using var agent = factory.CreateAgentClient();

        var (response, body) = await agent.PostJsonAsync("/ucp/v1/catalog/search", new { query = "Saperavi" });

        response.StatusCode.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body.ShouldConform(UcpSchemas.SearchResponse);
        body["ucp"]!["capabilities"]!.AsObject().Select(c => c.Key).Should().Equal("dev.ucp.shopping.catalog.search");
        var product = body["products"]!.AsArray().Single(p => p!["id"].Str() == "101")!;
        product["price_range"]!["min"]!["amount"]!.GetValue<long>().Should().Be(3450);
        product["price_range"]!["min"]!["currency"].Str().Should().Be("GEL");
    }

    [Fact]
    public async Task Search_CategoriesMatchAnyOfThem_AndThePriceFilterBounds()
    {
        using var agent = factory.CreateAgentClient();

        var (_, both) = await agent.PostJsonAsync(
            "/ucp/v1/catalog/search", new { filters = new { categories = Categories }, pagination = new { limit = 50 } });
        var (_, cheap) = await agent.PostJsonAsync(
            "/ucp/v1/catalog/search",
            new { context = new { currency = "GEL" }, filters = new { categories = Categories, price = new { max = 1000 } }, pagination = new { limit = 50 } });

        both.ShouldConform(UcpSchemas.SearchResponse);
        Ids(both).Should().Contain(["101", "103"]);
        Ids(cheap).Should().Contain("103").And.NotContain("101");
    }

    [Fact]
    public async Task Search_PriceFilterInAnotherCurrency_IsIgnoredAndSaysSo()
    {
        using var agent = factory.CreateAgentClient();

        var (_, body) = await agent.PostJsonAsync(
            "/ucp/v1/catalog/search", new { query = "Saperavi", context = new { currency = "USD" }, filters = new { price = new { max = 1 } } });

        body.ShouldConform(UcpSchemas.SearchResponse);
        Ids(body).Should().Contain("101");
        body["messages"]!.AsArray().Should().ContainSingle(m => m!["code"].Str() == "filter_ignored");
    }

    [Fact]
    public async Task Lookup_CorrelatesEachIdentifierAndReportsTheUnknownOnes()
    {
        using var agent = factory.CreateAgentClient();

        string[] ids = ["101", "101", "999999"];
        var (response, body) = await agent.PostJsonAsync("/ucp/v1/catalog/lookup", new { ids });

        response.StatusCode.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body.ShouldConform(UcpSchemas.LookupResponse);
        var product = body["products"]!.AsArray().Should().ContainSingle().Subject!;
        product["variants"]![0]!["inputs"]![0]!["id"].Str().Should().Be("101");
        body["messages"]!.AsArray().Should().ContainSingle(m => m!["code"].Str() == "not_found");
    }

    [Fact]
    public async Task GetProduct_ForAnUnknownId_IsABusinessOutcome()
    {
        using var agent = factory.CreateAgentClient();

        var (response, body) = await agent.PostJsonAsync("/ucp/v1/catalog/product", new { id = "999999" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body.ShouldConform(UcpSchemas.ErrorResponse);
        body["messages"]![0]!["code"].Str().Should().Be("not_found");
    }

    [Fact]
    public async Task GetProduct_ReturnsTheProduct()
    {
        using var agent = factory.CreateAgentClient();

        var (response, body) = await agent.PostJsonAsync("/ucp/v1/catalog/product", new { id = "103" });

        response.StatusCode.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body.ShouldConform(UcpSchemas.GetProductResponse);
        body["product"]!["title"].Str().Should().Be("Churchkhela with walnuts");
    }
}
