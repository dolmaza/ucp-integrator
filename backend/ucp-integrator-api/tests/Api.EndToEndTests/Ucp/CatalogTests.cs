using System.Net;

namespace UcpIntegrator.Api.EndToEndTests.Ucp;

[Collection(UcpApiTestGroup.Name)]
public sealed class CatalogTests(UcpApiFactory factory)
{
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
