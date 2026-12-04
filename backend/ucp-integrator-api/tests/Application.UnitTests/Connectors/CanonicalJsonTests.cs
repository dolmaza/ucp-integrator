using System.Text.Json.Nodes;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Connectors.Canonical;
using UcpIntegrator.Domain.Connectors.Operations;

namespace UcpIntegrator.Application.UnitTests.Connectors;

public sealed class CanonicalJsonTests
{
    [Fact]
    public void Bind_AcceptsNumbersForStringsAndStringsForNumbers()
    {
        var order = CanonicalJson.Bind<CanonicalOrder>(JsonNode.Parse("""
            { "ref": 1001, "status": "onHold", "total": { "amountMinor": "6710", "currency": "GEL" } }
            """));

        order.Value.Should().Be(new CanonicalOrder("1001", OrderStatus.OnHold, new Money(6710, "GEL")));
    }

    [Theory]
    [InlineData("""{ "status": "pending", "total": { "amountMinor": 1, "currency": "GEL" } }""", "ref")]
    [InlineData("""{ "ref": null, "status": "pending", "total": { "amountMinor": 1, "currency": "GEL" } }""", "Ref")]
    [InlineData("""{ "ref": "1", "status": "pending", "total": { "amountMinor": 1, "currency": "GEL" }, "colour": "red" }""", "colour")]
    [InlineData("""{ "ref": "1", "status": "shipped-ish", "total": { "amountMinor": 1, "currency": "GEL" } }""", "status")]
    [InlineData("""{ "ref": "1", "status": "pending", "total": { "amountMinor": 12.5, "currency": "GEL" } }""", "amountMinor")]
    public void Bind_RejectsOutputThatBreaksTheContract(string json, string mentioned)
    {
        var result = CanonicalJson.Bind<CanonicalOrder>(JsonNode.Parse(json));

        result.Error.Code.Should().Be(CanonicalJson.ContractViolationCode);
        result.Error.Message.Should().ContainEquivalentOf(mentioned);
        result.Error.Message.Should().NotContain("LineNumber");
    }

    [Fact]
    public void Bind_RejectsNothing() =>
        CanonicalJson.Bind<CanonicalOrder>(null).Error.Code.Should().Be(CanonicalJson.ContractViolationCode);

    [Fact]
    public void Contracts_DescribeEveryOperationInTheCatalog()
    {
        OperationContracts.All.Select(c => c.Key).Should().Equal(OperationCatalog.All.Select(o => o.Key));
        OperationContracts.Get(OperationKeys.CartGet).ResultName.Should().Be("cart_get");
    }

    [Fact]
    public void Schemas_AreStrictAndMatchTheWireTypes()
    {
        var schema = CanonicalJson.SchemaOf(typeof(CanonicalCart));

        schema["additionalProperties"]!.GetValue<bool>().Should().BeFalse();
        schema["required"]!.AsArray().Select(r => (string)r!).Should().Contain(["ref", "currency", "lines", "subtotal", "total"]);
        ((string)schema["properties"]!["ref"]!["type"]!).Should().Be("string");
    }
}
